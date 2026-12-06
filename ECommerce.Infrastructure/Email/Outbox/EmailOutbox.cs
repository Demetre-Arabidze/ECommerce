using System.Security.Cryptography;
using System.Text;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;

namespace ECommerce.Infrastructure.Email.Outbox;

internal sealed class EmailOutbox(ApplicationDbContext db, OutboxPayloadProtector protector) : IEmailOutbox
{
    public void Enqueue(string deduplicationKey, EmailMessageDto message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(deduplicationKey) || deduplicationKey.Length > 256)
            throw new ArgumentException("Use an opaque email event key of 1 to 256 characters.", nameof(deduplicationKey));

        var id = Guid.NewGuid();
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = id,
            DeduplicationKeyHash = SHA256.HashData(Encoding.UTF8.GetBytes(deduplicationKey)),
            ProtectedPayload = protector.Protect(id, message)
        });
    }
}
