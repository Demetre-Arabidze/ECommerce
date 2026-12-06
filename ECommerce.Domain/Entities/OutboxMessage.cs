using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities;

public sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public required byte[] DeduplicationKeyHash { get; init; }
    public byte[]? ProtectedPayload { get; init; }
    public OutboxMessageStatus Status { get; init; }
    public int AttemptCount { get; init; }
    public Guid? LeaseId { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    // Next attempt when pending, lease expiration when processing, null when finished.
    public DateTime? AvailableAtUtc { get; init; }
    public DateTime? FinishedAtUtc { get; init; }
    public string? LastFailure { get; init; }
}
