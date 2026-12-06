using System.Collections.Concurrent;
using System.Net;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal sealed class WriteBarrier(bool commitFirstBeforeSecond = false)
{
    private readonly ConcurrentDictionary<DbContextId, byte> _arrivals = new();
    private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _firstResponse = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrivalCount;

    internal async Task ArriveAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        if (!_arrivals.TryAdd(db.ContextId, 0))
        {
            return;
        }

        var arrival = Interlocked.Increment(ref _arrivalCount);
        if (arrival == 2)
        {
            _bothArrived.TrySetResult();
        }

        await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        if (commitFirstBeforeSecond && arrival == 2)
        {
            await _firstResponse.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
    }

    internal void ResponseCompleted() => _firstResponse.TrySetResult();

    internal void VerifyOverlap() => Assert.Equal(2, _arrivals.Count);
}

internal sealed record RaceOutcome(HttpStatusCode First, HttpStatusCode Second)
{
    internal HttpStatusCode[] Codes => [First, Second];

    internal void ExpectOneAccepted(HttpStatusCode success, HttpStatusCode rejected) =>
        Assert.Equal(new[] { success, rejected }.Order(), Codes.Order());
}

internal static class OverlappingWrites
{
    internal static async Task<RaceOutcome> AtSaveAsync<TEntity>(this ApiFixture fixture,
        Func<CancellationToken, Task<HttpResponseMessage>> first,
        Func<CancellationToken, Task<HttpResponseMessage>> second,
        bool commitFirstBeforeSecond = false) where TEntity : class
    {
        var barrier = new WriteBarrier(commitFirstBeforeSecond);
        fixture.Probes.BeforeSave = (db, ct) =>
            db.ChangeTracker.Entries<TEntity>().Any(entry => entry.State is EntityState.Added or EntityState.Modified)
                ? barrier.ArriveAsync(db, ct)
                : Task.CompletedTask;
        try
        {
            return await RunAsync(fixture, barrier, first, second);
        }
        finally
        {
            fixture.Probes.BeforeSave = null;
        }
    }

    internal static async Task<RaceOutcome> AtStockWriteAsync(this ApiFixture fixture,
        Func<CancellationToken, Task<HttpResponseMessage>> first,
        Func<CancellationToken, Task<HttpResponseMessage>> second)
    {
        var barrier = new WriteBarrier();
        fixture.Probes.BeforeStock = write => barrier.ArriveAsync(write.Db, TestContext.Current.CancellationToken);
        try
        {
            return await RunAsync(fixture, barrier, first, second);
        }
        finally
        {
            fixture.Probes.BeforeStock = null;
        }
    }

    internal static async Task<RaceOutcome> AtRegistrationLockAsync(this ApiFixture fixture,
        Func<CancellationToken, Task<HttpResponseMessage>> first,
        Func<CancellationToken, Task<HttpResponseMessage>> second)
    {
        var barrier = new WriteBarrier();
        fixture.Probes.BeforeRegistrationLock = barrier.ArriveAsync;
        try
        {
            return await RunAsync(fixture, barrier, first, second);
        }
        finally
        {
            fixture.Probes.BeforeRegistrationLock = null;
        }
    }

    internal static async Task<RaceOutcome> AtCheckoutLockAsync(this ApiFixture fixture,
        Func<CancellationToken, Task<HttpResponseMessage>> first,
        Func<CancellationToken, Task<HttpResponseMessage>> second)
    {
        var barrier = new WriteBarrier();
        fixture.Probes.BeforeCheckoutLock = barrier.ArriveAsync;
        try
        {
            return await RunAsync(fixture, barrier, first, second);
        }
        finally
        {
            fixture.Probes.BeforeCheckoutLock = null;
        }
    }

    private static async Task<RaceOutcome> RunAsync(ApiFixture fixture, WriteBarrier barrier,
        Func<CancellationToken, Task<HttpResponseMessage>> first,
        Func<CancellationToken, Task<HttpResponseMessage>> second)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        fixture.Diagnostics.Drain();

        async Task<HttpStatusCode> SendAsync(Func<CancellationToken, Task<HttpResponseMessage>> send)
        {
            using var response = await send(deadline.Token);
            barrier.ResponseCompleted();
            return response.StatusCode;
        }

        var codes = await Task.WhenAll(SendAsync(first), SendAsync(second));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"HTTP {(int)codes[0]} / {(int)codes[1]}. Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        barrier.VerifyOverlap();
        return new RaceOutcome(codes[0], codes[1]);
    }
}
