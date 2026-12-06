using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Email;
using ECommerce.Infrastructure.Email.Outbox;
using ECommerce.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class EmailOutboxTests(ApiFixture fixture)
{
    private static readonly EmailMessageDto Preview = new("outbox-recipient@example.test", "Outbox preview", "<p>Synthetic notice</p>", true)
    {
        PlainTextAlternative = "Synthetic notice"
    };

    [Fact]
    public async Task DisposableDatabaseAppliedTheOutboxMigration()
    {
        await using var db = fixture.OpenVerificationContext();
        var migrations = (await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken)).ToArray();
        Assert.Contains(migrations, migration => migration.EndsWith("_AddEmailOutbox", StringComparison.Ordinal));
        Assert.Equal(db.Database.GetMigrations(), migrations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnqueueSharesTheBusinessSaveAndTransaction(bool commit)
    {
        await using var test = CreateHarness();
        await using var scope = test.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var name = $"outbox-{Guid.NewGuid():N}";

        async Task SaveBusinessOperation()
        {
            db.Categories.Add(new Category { Name = name, Description = "Synthetic category" });
            services.GetRequiredService<IEmailOutbox>().Enqueue(name, Preview);
            Assert.Equal(0, await db.OutboxMessages.CountAsync(test.Token));
            await unitOfWork.SaveChangesAsync(test.Token);
            Assert.Equal(1, await db.OutboxMessages.CountAsync(test.Token));
            if (!commit)
                throw new InvalidOperationException("Abort this synthetic transaction.");
        }

        if (commit)
            await unitOfWork.ExecuteInTransactionAsync(SaveBusinessOperation);
        else
            await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(SaveBusinessOperation));

        await using var verification = fixture.OpenVerificationContext();
        Assert.Equal(commit, await verification.Categories.AnyAsync(category => category.Name == name, test.Token));
        Assert.Equal(commit ? 1 : 0, await verification.OutboxMessages.CountAsync(test.Token));
    }

    [Fact]
    public async Task DatabaseRejectsTheSameDeduplicationKeyFromAnotherScope()
    {
        await using var test = CreateHarness();
        await test.EnqueueAsync("preview:dedupe", Preview);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => test.EnqueueAsync("preview:dedupe", Preview with { Subject = "Duplicate" }));
        Assert.True(Assert.IsType<SqlException>(error.InnerException).Number is 2601 or 2627);
        Assert.True(await test.ProcessNextAsync());
        Assert.Equal(Preview, Assert.Single(test.Transport.Messages));
        var row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Sent, row.Status);
        Assert.Equal(1, row.AttemptCount);
        var sentReplay = await Assert.ThrowsAsync<DbUpdateException>(() => test.EnqueueAsync("preview:dedupe", Preview));
        Assert.True(Assert.IsType<SqlException>(sentReplay.InnerException).Number is 2601 or 2627);
    }

    [Fact]
    public async Task WorkerClaimsOnAConnectionPreviouslySetToSerializable()
    {
        await using var test = CreateHarness();
        await test.EnqueueAsync("preview:serializable-connection", Preview);
        await using var scope = test.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.OpenConnectionAsync(test.Token);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION ISOLATION LEVEL SERIALIZABLE", test.Token);

        var processor = scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>();
        Assert.True(await processor.ProcessNextAsync(test.Token));
        Assert.Equal(OutboxMessageStatus.Sent, (await test.ReadAsync()).Status);
        Assert.Equal(Preview, Assert.Single(test.Transport.Messages));
    }

    [Fact]
    public async Task HostedWorkerDeliversOneProtectedMultipartMessageAndClearsItsPayload()
    {
        await using var test = CreateHarness();
        await test.EnqueueAsync("preview:protected", Preview);
        var queued = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Pending, queued.Status);
        Assert.Equal(0, queued.AttemptCount);
        Assert.NotNull(queued.ProtectedPayload);
        var storedBytes = Encoding.UTF8.GetString(queued.ProtectedPayload);
        Assert.DoesNotContain(Preview.RecipientAddress, storedBytes);
        Assert.DoesNotContain(Preview.Subject, storedBytes);
        Assert.DoesNotContain(Preview.PlainTextAlternative!, storedBytes);

        var worker = test.Services.GetServices<IHostedService>().Single();
        await worker.StartAsync(test.Token);
        try
        {
            OutboxMessage row;
            do
            {
                row = await test.ReadAsync();
                if (row.Status == OutboxMessageStatus.Sent)
                    break;
                await Task.Delay(25, test.Token);
            } while (true);

            Assert.Equal(Preview, Assert.Single(test.Transport.Messages));
            Assert.Equal(1, row.AttemptCount);
            Assert.NotNull(row.FinishedAtUtc);
            Assert.Null(row.LeaseId);
            Assert.Null(row.AvailableAtUtc);
            Assert.Null(row.ProtectedPayload);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task TransientFailureBacksOffBeforeRetryingAndPreservesTheMessage()
    {
        await using var test = CreateHarness(send: (attempt, _) => attempt == 1
            ? Task.FromException(new TimeoutException("Synthetic SMTP timeout")) : Task.CompletedTask);
        await test.EnqueueAsync("preview:retry", Preview);
        var before = DateTime.UtcNow;

        Assert.True(await test.ProcessNextAsync());
        var row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Pending, row.Status);
        Assert.Equal(1, row.AttemptCount);
        Assert.Equal("smtp-timeout", row.LastFailure);
        Assert.Null(row.LeaseId);
        Assert.InRange(row.AvailableAtUtc!.Value, before.AddSeconds(29), DateTime.UtcNow.AddSeconds(31));
        Assert.False(await test.ProcessNextAsync());

        await test.MakeAvailableAsync(row.Id);
        Assert.True(await test.ProcessNextAsync());
        Assert.Equal(new[] { Preview, Preview }, test.Transport.Messages.ToArray());
        row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Sent, row.Status);
        Assert.Equal(2, row.AttemptCount);
        Assert.Null(row.LastFailure);
    }

    [Fact]
    public async Task ExhaustedAttemptsPermanentlyFailWithoutStoringTheSmtpError()
    {
        await using var test = CreateHarness(maxAttempts: 2, send: (_, _) =>
            Task.FromException(new EmailDeliveryException($"Private relay text for {Preview.RecipientAddress}")));
        await test.EnqueueAsync("preview:limit", Preview);
        Assert.True(await test.ProcessNextAsync());
        await test.MakeAvailableAsync((await test.ReadAsync()).Id);
        Assert.True(await test.ProcessNextAsync());

        var row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Failed, row.Status);
        Assert.Equal(2, row.AttemptCount);
        Assert.Equal("smtp-delivery-failed", row.LastFailure);
        Assert.NotNull(row.FinishedAtUtc);
        Assert.Null(row.LeaseId);
        Assert.Null(row.AvailableAtUtc);
        Assert.NotNull(row.ProtectedPayload);
        Assert.False(await test.ProcessNextAsync());
        Assert.Equal(2, test.Transport.Messages.Count);
    }

    [Fact]
    public async Task ConcurrentWorkersClaimDifferentRowsAndDoNotHoldDatabaseLocksDuringDelivery()
    {
        var entered = new SemaphoreSlim(0);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var test = CreateHarness(send: (_, token) =>
        {
            entered.Release();
            return release.Task.WaitAsync(token);
        });
        using var signal = entered;
        await test.EnqueueAsync("preview:first", Preview);
        var second = Preview with { Subject = "Second preview" };
        await test.EnqueueAsync("preview:second", second);

        async Task<bool> StartTogetherAsync()
        {
            await start.Task.WaitAsync(test.Token);
            return await test.ProcessNextAsync();
        }

        var firstWorker = StartTogetherAsync();
        var secondWorker = StartTogetherAsync();
        try
        {
            start.SetResult();
            await entered.WaitAsync(test.Token);
            await entered.WaitAsync(test.Token);
            Assert.False(await test.ProcessNextAsync());
            var claimed = await test.RowsAsync();
            Assert.Equal(2, claimed.Count);
            Assert.All(claimed, row =>
            {
                Assert.Equal(OutboxMessageStatus.Processing, row.Status);
                Assert.Equal(1, row.AttemptCount);
                Assert.NotNull(row.LeaseId);
            });
            Assert.NotEqual(claimed[0].LeaseId, claimed[1].LeaseId);
            Assert.Equal(2, test.Transport.Messages.Count);
            Assert.Contains(Preview, test.Transport.Messages);
            Assert.Contains(second, test.Transport.Messages);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(firstWorker, secondWorker);
        }

        Assert.All(await test.RowsAsync(), row => Assert.Equal(OutboxMessageStatus.Sent, row.Status));
    }

    [Fact]
    public async Task InterruptedAttemptCanBeRecoveredAfterItsLeaseExpires()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var test = CreateHarness(send: (attempt, token) =>
        {
            entered.TrySetResult();
            return attempt == 1 ? Task.Delay(Timeout.Infinite, token) : Task.CompletedTask;
        });
        await test.EnqueueAsync("preview:interrupted", Preview);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(test.Token);
        var interrupted = test.ProcessNextAsync(stopping.Token);
        await RequireTransportEnteredAsync(entered.Task, interrupted, test.Token);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => interrupted);
        var leased = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Processing, leased.Status);
        Assert.False(await test.ProcessNextAsync());

        await test.MakeAvailableAsync(leased.Id);
        Assert.True(await test.ProcessNextAsync());
        var recovered = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Sent, recovered.Status);
        Assert.Equal(2, recovered.AttemptCount);
        Assert.Equal(2, test.Transport.Messages.Count);
    }

    [Fact]
    public async Task ExpiredFinalAttemptFailsWithoutSendingAgain()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var test = CreateHarness(maxAttempts: 1, send: (_, token) =>
        {
            started.TrySetResult();
            return Task.Delay(Timeout.Infinite, token);
        });
        await test.EnqueueAsync("preview:final-lease", Preview);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(test.Token);
        var interrupted = test.ProcessNextAsync(stopping.Token);
        await RequireTransportEnteredAsync(started.Task, interrupted, test.Token);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => interrupted);

        await test.MakeAvailableAsync((await test.ReadAsync()).Id);
        Assert.True(await test.ProcessNextAsync());
        var row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Failed, row.Status);
        Assert.Equal(1, row.AttemptCount);
        Assert.Equal("lease-expired", row.LastFailure);
        Assert.Null(row.LeaseId);
        Assert.Null(row.AvailableAtUtc);
        Assert.Single(test.Transport.Messages);
    }

    [Fact]
    public async Task StaleWorkerCannotCompleteAnotherWorkersLease()
    {
        var entered = new[] { new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var release = new[] { new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var test = CreateHarness(send: (attempt, token) =>
        {
            entered[attempt - 1].SetResult();
            return release[attempt - 1].Task.WaitAsync(token);
        });
        await test.EnqueueAsync("preview:stale-worker", Preview);
        var oldWorker = test.ProcessNextAsync();
        await RequireTransportEnteredAsync(entered[0].Task, oldWorker, test.Token);
        var firstLease = await test.ReadAsync();
        await test.MakeAvailableAsync(firstLease.Id);

        var newWorker = test.ProcessNextAsync();
        try
        {
            await RequireTransportEnteredAsync(entered[1].Task, newWorker, test.Token);
            var secondLease = await test.ReadAsync();
            Assert.NotNull(firstLease.LeaseId);
            Assert.NotNull(secondLease.LeaseId);
            Assert.NotEqual(firstLease.LeaseId, secondLease.LeaseId);
            release[0].SetResult();
            Assert.True(await oldWorker);
            var afterStaleCompletion = await test.ReadAsync();
            Assert.Equal(OutboxMessageStatus.Processing, afterStaleCompletion.Status);
            Assert.Equal(secondLease.LeaseId, afterStaleCompletion.LeaseId);
            Assert.NotNull(afterStaleCompletion.ProtectedPayload);
        }
        finally
        {
            release[0].TrySetResult();
            release[1].TrySetResult();
            await Task.WhenAll(oldWorker, newWorker);
        }

        var row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Sent, row.Status);
        Assert.Equal(2, row.AttemptCount);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task DisabledProcessingNeverConsumesAnAttempt(bool outboxEnabled, bool smtpEnabled)
    {
        await using var test = CreateHarness(outboxEnabled: outboxEnabled, smtpEnabled: smtpEnabled);
        await test.EnqueueAsync("preview:disabled", Preview);
        var worker = Assert.IsAssignableFrom<BackgroundService>(test.Services.GetServices<IHostedService>().Single());
        await worker.StartAsync(test.Token);
        await worker.ExecuteTask!.WaitAsync(test.Token);
        await worker.StopAsync(test.Token);
        Assert.False(await test.ProcessNextAsync());

        var row = await test.ReadAsync();
        Assert.Equal(0, row.AttemptCount);
        Assert.Equal(OutboxMessageStatus.Pending, row.Status);
        Assert.Null(row.LeaseId);
        Assert.Empty(test.Transport.Messages);
    }

    [Fact]
    public async Task TamperedPayloadFailsBeforeTransportUsingASanitizedFailureCode()
    {
        await using var test = CreateHarness();
        await test.EnqueueAsync("preview:tampered", Preview);
        var row = await test.ReadAsync();
        row.ProtectedPayload![^1] ^= 1;
        await using (var db = fixture.OpenVerificationContext())
        {
            await db.OutboxMessages.Where(message => message.Id == row.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(message => message.ProtectedPayload, row.ProtectedPayload), test.Token);
        }

        Assert.True(await test.ProcessNextAsync());
        row = await test.ReadAsync();
        Assert.Equal(OutboxMessageStatus.Failed, row.Status);
        Assert.Equal("payload-unreadable", row.LastFailure);
        Assert.Empty(test.Transport.Messages);
    }

    private Harness CreateHarness(int maxAttempts = 5, bool outboxEnabled = true, bool smtpEnabled = true,
        Func<int, CancellationToken, Task>? send = null) => new(fixture, maxAttempts, outboxEnabled, smtpEnabled, send);

    private static async Task RequireTransportEnteredAsync(Task entered, Task<bool> worker, CancellationToken cancellationToken)
    {
        if (await Task.WhenAny(entered, worker).WaitAsync(cancellationToken) == worker)
        {
            var claimed = await worker;
            Assert.Fail($"Worker exited before calling the fake transport (claimed: {claimed}).");
        }
    }

    private sealed class FakeTransport(Func<int, CancellationToken, Task>? send) : IEmailService
    {
        private int _calls;
        public ConcurrentQueue<EmailMessageDto> Messages { get; } = new();

        public Task SendAsync(EmailMessageDto message, CancellationToken cancellationToken = default)
        {
            Messages.Enqueue(message);
            return send?.Invoke(Interlocked.Increment(ref _calls), cancellationToken) ?? Task.CompletedTask;
        }
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly ApiFixture _fixture;
        private readonly CancellationTokenSource _deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        public Harness(ApiFixture fixture, int maxAttempts, bool outboxEnabled, bool smtpEnabled, Func<int, CancellationToken, Task>? send)
        {
            _fixture = fixture;
            _deadline.CancelAfter(TimeSpan.FromSeconds(20));
            using var verification = fixture.OpenVerificationContext();
            var connectionString = verification.Database.GetConnectionString();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EmailOutbox:Enabled"] = outboxEnabled.ToString(),
                ["EmailOutbox:EncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["EmailOutbox:MaxAttempts"] = maxAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["EmailOutbox:PollIntervalSeconds"] = "1"
            }).Build());
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.Configure<EmailSettings>(email => email.Enabled = smtpEnabled);
            Transport = new FakeTransport(send);
            services.AddSingleton<IEmailService>(Transport);
            services.AddEmailOutbox();
            Services = services.BuildServiceProvider();
        }

        public ServiceProvider Services { get; }
        public FakeTransport Transport { get; }
        public CancellationToken Token => _deadline.Token;

        public async Task EnqueueAsync(string key, EmailMessageDto message)
        {
            await using var scope = Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IEmailOutbox>().Enqueue(key, message);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Token);
        }

        public async Task<bool> ProcessNextAsync(CancellationToken? cancellationToken = null)
        {
            await using var scope = Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>().ProcessNextAsync(cancellationToken ?? Token);
        }

        public async Task<OutboxMessage> ReadAsync() => Assert.Single(await RowsAsync());

        public async Task<List<OutboxMessage>> RowsAsync()
        {
            await using var db = _fixture.OpenVerificationContext();
            return await db.OutboxMessages.AsNoTracking().OrderBy(message => message.Id).ToListAsync(Token);
        }

        public async Task MakeAvailableAsync(Guid id)
        {
            await using var db = _fixture.OpenVerificationContext();
            Assert.Equal(1, await db.OutboxMessages.Where(message => message.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(message => message.AvailableAtUtc, DateTime.UtcNow.AddMinutes(-1)), Token));
        }

        public async ValueTask DisposeAsync()
        {
            await _deadline.CancelAsync();
            _deadline.Dispose();
            await Services.DisposeAsync();
            // Only this test class writes the outbox in the disposable API database. Its cases run serially.
            await using var db = _fixture.OpenVerificationContext();
            await db.OutboxMessages.ExecuteDeleteAsync();
        }
    }
}
