using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.DTOs.Users;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class PasswordChangeEmailNotificationTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Profile = "/api/users/me";
    private const string Password = Profile + "/password";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SuccessfulChangeQueuesOneCredentialFreeEmailAndRevokesExistingJwtSessions()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client);
        var first = await client.LoginAsync(account);
        var concurrentSession = await client.LoginAsync(account);
        client.UseBearer(first.Token);
        var next = ApiRequests.NewRegistration().Password;

        await ChangeSuccessfullyAsync(client, account.Password, next);
        var row = Assert.Single(await OutboxRowsAsync());
        Assert.Equal((OutboxMessageStatus.Pending, 0), (row.Status, row.AttemptCount));
        Assert.Empty(transport.Messages);
        await AssertRevokedAsync(client, first.Token);
        await AssertRevokedAsync(client, concurrentSession.Token);
        await AssertPasswordRejectedAsync(client, account.Email, account.Password);
        var renewed = await client.LoginAsync(new RegisterRequestDto { Email = account.Email, Password = next });
        client.UseBearer(renewed.Token);
        Assert.Equal(first.UserId, (await client.GetAsync<UserProfileDto>(Profile)).Id);

        Assert.True(await ProcessNextAsync(host));
        Assert.False(await ProcessNextAsync(host));
        var message = Assert.Single(transport.Messages);
        AssertMessage(message, account.Email);
        foreach (var secret in new[] { account.Password, next, first.Token, concurrentSession.Token, renewed.Token })
        {
            Assert.DoesNotContain(secret, message.Subject);
            Assert.DoesNotContain(secret, message.Body);
            Assert.DoesNotContain(secret, message.PlainTextAlternative);
        }
    }

    [Theory]
    [InlineData("incorrect current")]
    [InlineData("same password")]
    [InlineData("weak password")]
    [InlineData("mismatched confirmation")]
    [InlineData("too short")]
    public async Task FailedPasswordChangesKeepTheCurrentSessionAndQueueNothing(string failure)
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client);
        var session = await client.LoginAsync(account);
        client.UseBearer(session.Token);
        var (current, next, confirmation) = failure switch
        {
            "incorrect current" => (ApiRequests.NewRegistration().Password, ApiRequests.NewRegistration().Password, null),
            "same password" => (account.Password, account.Password, null),
            "weak password" => (account.Password, "lowercaseonly", null),
            "mismatched confirmation" => (account.Password, ApiRequests.NewRegistration().Password, ApiRequests.NewRegistration().Password),
            _ => (account.Password, "T1short", null)
        };

        using var rejected = await ChangeAsync(client, current, next, Ct, confirmation);
        if (failure == "incorrect current")
            await rejected.ExpectErrorAsync(HttpStatusCode.BadRequest, "Current password is incorrect.");
        else if (failure == "same password")
            await rejected.ExpectErrorAsync(HttpStatusCode.BadRequest, "New password must be different from the current password.");
        else
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        Assert.Empty(await OutboxRowsAsync());
        Assert.Empty(transport.Messages);
        Assert.Equal(session.UserId, (await client.GetAsync<UserProfileDto>(Profile)).Id);
        Assert.Equal(session.UserId, (await client.LoginAsync(account)).UserId);
    }

    [Fact]
    public async Task OutboxInsertFailureRollsBackPasswordAndJwtRevocation()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client);
        var session = await client.LoginAsync(account);
        client.UseBearer(session.Token);
        var next = ApiRequests.NewRegistration().Password;
        var conflictedWithOutboxInsert = false;
        fixture.Diagnostics.Drain();
        fixture.Probes.BeforeSave = async (db, ct) =>
        {
            var staged = db.ChangeTracker.Entries<OutboxMessage>().SingleOrDefault(entry => entry.State == EntityState.Added);
            if (staged is null)
                return;

            Assert.NotNull(db.Database.CurrentTransaction);
            Assert.Contains(db.ChangeTracker.Entries<ApplicationUser>(), entry =>
                entry.Entity.Id == session.UserId && entry.State == EntityState.Unchanged);
            // Force a real unique-index failure when EF inserts the email, after Identity's save.
            Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.OutboxMessages ([Id], [DeduplicationKeyHash], [Status], [AttemptCount], [AvailableAtUtc])
                VALUES ({Guid.NewGuid()}, {staged.Entity.DeduplicationKeyHash}, {(int)OutboxMessageStatus.Sent}, 0, NULL);
                """, ct));
            conflictedWithOutboxInsert = true;
        };

        try
        {
            using var failed = await ChangeAsync(client, account.Password, next, Ct);
            await failed.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.BeforeSave = null;
        }

        Assert.True(conflictedWithOutboxInsert);
        Assert.Contains(fixture.Diagnostics.Drain(), diagnostic => diagnostic.Contains("2601", StringComparison.Ordinal));
        Assert.Empty(await OutboxRowsAsync());
        Assert.Empty(transport.Messages);
        Assert.Equal(session.UserId, (await client.GetAsync<UserProfileDto>(Profile)).Id);
        await AssertPasswordRejectedAsync(client, account.Email, next);
        Assert.Equal(session.UserId, (await client.LoginAsync(account)).UserId);
    }

    [Fact]
    public async Task SeparateSuccessfulChangesCreateDistinctEvents()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client);
        var first = await client.LoginAsync(account);
        client.UseBearer(first.Token);
        var secondPassword = ApiRequests.NewRegistration().Password;
        var thirdPassword = ApiRequests.NewRegistration().Password;

        await ChangeSuccessfullyAsync(client, account.Password, secondPassword);
        var second = await client.LoginAsync(new RegisterRequestDto { Email = account.Email, Password = secondPassword });
        client.UseBearer(second.Token);
        await ChangeSuccessfullyAsync(client, secondPassword, thirdPassword);
        await AssertRevokedAsync(client, second.Token);

        var rows = await OutboxRowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.NotEqual(Convert.ToHexString(rows[0].DeduplicationKeyHash), Convert.ToHexString(rows[1].DeduplicationKeyHash));
        Assert.True(await ProcessNextAsync(host));
        Assert.True(await ProcessNextAsync(host));
        Assert.False(await ProcessNextAsync(host));
        Assert.Equal(2, transport.Messages.Count);
        Assert.All(transport.Messages, message => AssertMessage(message, account.Email));
    }

    [Fact]
    public async Task ConcurrentChangesWithTheSameCurrentPasswordCommitOnlyOneNotification()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var left = host.CreateApiClient();
        using var right = host.CreateApiClient();
        var account = await RegisterAsync(left);
        var first = await left.LoginAsync(account);
        var second = await right.LoginAsync(account);
        left.UseBearer(first.Token);
        right.UseBearer(second.Token);
        var leftPassword = ApiRequests.NewRegistration().Password;
        var rightPassword = ApiRequests.NewRegistration().Password;

        var responses = await fixture.AtSaveAsync<ApplicationUser>(
            token => ChangeAsync(left, account.Password, leftPassword, token),
            token => ChangeAsync(right, account.Password, rightPassword, token));

        responses.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.BadRequest);
        Assert.Single(await OutboxRowsAsync());
        await AssertRevokedAsync(left, first.Token);
        await AssertRevokedAsync(right, second.Token);
        var leftWon = responses.First == HttpStatusCode.OK;
        await AssertPasswordRejectedAsync(left, account.Email, leftWon ? rightPassword : leftPassword);
        var winningPassword = leftWon ? leftPassword : rightPassword;
        Assert.Equal(first.UserId, (await left.LoginAsync(new RegisterRequestDto { Email = account.Email, Password = winningPassword })).UserId);
    }

    [Fact]
    public async Task UnconfirmedAccountChangesPasswordWithoutEmailAndLaterConfirmationDoesNotBackfill()
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client, confirmed: false);
        var first = await client.LoginAsync(account);
        client.UseBearer(first.Token);
        var next = ApiRequests.NewRegistration().Password;

        await ChangeSuccessfullyAsync(client, account.Password, next);
        await AssertRevokedAsync(client, first.Token);
        Assert.Empty(await OutboxRowsAsync());
        await ConfirmEmailAsync(first.UserId);
        Assert.Empty(await OutboxRowsAsync());

        var renewed = await client.LoginAsync(new RegisterRequestDto { Email = account.Email, Password = next });
        client.UseBearer(renewed.Token);
        await ChangeSuccessfullyAsync(client, next, ApiRequests.NewRegistration().Password);
        Assert.Single(await OutboxRowsAsync());
        Assert.True(await ProcessNextAsync(host));
        AssertMessage(Assert.Single(transport.Messages), account.Email);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task DisabledConfigurationAllowsPasswordChangeWithoutQueueing(bool enabled, bool smtp, bool outbox)
    {
        var transport = new FakeEmailService();
        await using var host = fixture.CreatePasswordChangeEmailHost(transport, enabled, smtp, outbox);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client);
        var session = await client.LoginAsync(account);
        client.UseBearer(session.Token);
        var next = ApiRequests.NewRegistration().Password;

        await ChangeSuccessfullyAsync(client, account.Password, next);
        Assert.Empty(await OutboxRowsAsync());
        Assert.Empty(transport.Messages);
        await AssertRevokedAsync(client, session.Token);
        Assert.Equal(session.UserId, (await client.LoginAsync(new RegisterRequestDto { Email = account.Email, Password = next })).UserId);
    }

    [Fact]
    public async Task UnavailableSmtpRetriesEmailWithoutAffectingTheCommittedPassword()
    {
        var transport = new FakeEmailService(unavailable: true);
        await using var host = fixture.CreatePasswordChangeEmailHost(transport);
        using var client = host.CreateApiClient();
        var account = await RegisterAsync(client);
        var session = await client.LoginAsync(account);
        client.UseBearer(session.Token);
        var next = ApiRequests.NewRegistration().Password;

        await ChangeSuccessfullyAsync(client, account.Password, next);
        Assert.Empty(transport.Messages);
        Assert.True(await ProcessNextAsync(host));
        var queued = Assert.Single(await OutboxRowsAsync());
        Assert.Equal((OutboxMessageStatus.Pending, 1, "smtp-delivery-failed"), (queued.Status, queued.AttemptCount, queued.LastFailure));
        await AssertRevokedAsync(client, session.Token);
        Assert.Equal(session.UserId, (await client.LoginAsync(new RegisterRequestDto { Email = account.Email, Password = next })).UserId);
    }

    private async Task<RegisterRequestDto> RegisterAsync(HttpClient client, bool confirmed = true)
    {
        var account = ApiRequests.NewRegistration();
        var session = await client.RegisterAsync(account);
        if (confirmed)
            await ConfirmEmailAsync(session.UserId);
        return account;
    }

    private async Task ConfirmEmailAsync(int id)
    {
        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(1, await db.Users.Where(user => user.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.EmailConfirmed, true), Ct));
    }

    private async Task<List<OutboxMessage>> OutboxRowsAsync()
    {
        await using var db = fixture.OpenVerificationContext();
        return await db.OutboxMessages.AsNoTracking().ToListAsync(Ct);
    }

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string current, string next, CancellationToken ct,
        string? confirmation = null) => client.PutAsJsonAsync(Password, new ChangePasswordDto
    {
        CurrentPassword = current,
        NewPassword = next,
        ConfirmNewPassword = confirmation ?? next
    }, ct);

    private static async Task ChangeSuccessfullyAsync(HttpClient client, string current, string next)
    {
        using var response = await ChangeAsync(client, current, next, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task AssertRevokedAsync(HttpClient client, string token)
    {
        client.UseBearer(token);
        using var response = await client.GetAsync(Profile, Ct);
        await response.ExpectChallengeAsync();
    }

    private static async Task AssertPasswordRejectedAsync(HttpClient client, string email, string password)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password }, Ct);
        await response.ExpectErrorAsync(HttpStatusCode.Unauthorized, "Invalid email or password.");
    }

    private static async Task<bool> ProcessNextAsync(NexoraWebApplicationFactory host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>().ProcessNextAsync(Ct);
    }

    private static void AssertMessage(EmailMessageDto message, string recipient)
    {
        const string accountUrl = "https://store.example.test/account/security";
        const string guidance = "If you did not make this change, go to Nexora directly and contact support";
        Assert.Equal(recipient, message.RecipientAddress);
        Assert.Equal("Your Nexora password changed", message.Subject);
        Assert.True(message.IsHtml);
        Assert.Contains($"href=\"{accountUrl}\"", message.Body);
        Assert.Contains(guidance, message.Body);
        Assert.Contains($"Manage account security: {accountUrl}", message.PlainTextAlternative);
        Assert.Contains(guidance, message.PlainTextAlternative);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await using var db = fixture.OpenVerificationContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
    }
}
