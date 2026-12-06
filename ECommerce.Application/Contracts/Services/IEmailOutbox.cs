using ECommerce.Application.DTOs.Email;

namespace ECommerce.Application.Contracts.Services;

public interface IEmailOutbox
{
    /// <summary>Stages an email in the current unit of work. The caller saves and commits it.</summary>
    void Enqueue(string deduplicationKey, EmailMessageDto message);
}
