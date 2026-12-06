using System.Data;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Email.Outbox;

internal sealed class SqlEmailOutbox(ApplicationDbContext db)
{
    internal async Task<ClaimedEmail?> ClaimAsync(Guid leaseId, EmailOutboxSettings settings, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("Email outbox processing requires a scope outside the caller's transaction.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        // The same connection pool also serves serializable business transactions. READPAST needs an explicit isolation level.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, deadline.Token);
        var result = await db.Database.SqlQuery<ClaimedEmail>($"""
            ;WITH candidate AS (
                SELECT TOP (1) *
                FROM dbo.OutboxMessages WITH (UPDLOCK, READPAST, READCOMMITTEDLOCK)
                WHERE [AvailableAtUtc] <= SYSUTCDATETIME() AND [Status] IN ({(int)OutboxMessageStatus.Pending}, {(int)OutboxMessageStatus.Processing})
                ORDER BY [AvailableAtUtc], [Id]
            )
            UPDATE candidate SET
                [LastFailure] = CASE WHEN [Status] = {(int)OutboxMessageStatus.Processing} THEN 'lease-expired'
                    ELSE [LastFailure] END,
                [Status] = CASE WHEN [AttemptCount] >= {settings.MaxAttempts} THEN {(int)OutboxMessageStatus.Failed}
                    ELSE {(int)OutboxMessageStatus.Processing} END,
                [LeaseId] = CASE WHEN [AttemptCount] >= {settings.MaxAttempts} THEN NULL ELSE {leaseId} END,
                [AvailableAtUtc] = CASE WHEN [AttemptCount] >= {settings.MaxAttempts} THEN NULL
                    ELSE DATEADD(second, {settings.LeaseSeconds}, SYSUTCDATETIME()) END,
                [FinishedAtUtc] = CASE WHEN [AttemptCount] >= {settings.MaxAttempts} THEN SYSUTCDATETIME() ELSE NULL END,
                [AttemptCount] = CASE WHEN [AttemptCount] >= {settings.MaxAttempts} THEN [AttemptCount] ELSE [AttemptCount] + 1 END
            OUTPUT inserted.[Id], inserted.[Status], inserted.[AttemptCount], inserted.[ProtectedPayload];
            """).ToListAsync(deadline.Token);
        await transaction.CommitAsync(deadline.Token);
        return result.SingleOrDefault();
    }

    internal Task<int> CompleteAsync(Guid id, Guid leaseId, OutboxMessageStatus status, string? failure,
        int retryDelaySeconds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.OutboxMessages SET
                [Status] = {(int)status}, [LeaseId] = NULL, [LastFailure] = {failure},
                [AvailableAtUtc] = CASE WHEN {(int)status} = {(int)OutboxMessageStatus.Pending}
                    THEN DATEADD(second, {retryDelaySeconds}, SYSUTCDATETIME()) ELSE NULL END,
                [FinishedAtUtc] = CASE WHEN {(int)status} = {(int)OutboxMessageStatus.Pending}
                    THEN NULL ELSE SYSUTCDATETIME() END,
                [ProtectedPayload] = CASE WHEN {(int)status} = {(int)OutboxMessageStatus.Sent}
                    THEN NULL ELSE [ProtectedPayload] END
            WHERE [Id] = {id} AND [Status] = {(int)OutboxMessageStatus.Processing} AND [LeaseId] = {leaseId}
                AND [AvailableAtUtc] > SYSUTCDATETIME();
            """, cancellationToken);

    internal sealed record ClaimedEmail(Guid Id, OutboxMessageStatus Status, int AttemptCount, byte[]? ProtectedPayload);
}
