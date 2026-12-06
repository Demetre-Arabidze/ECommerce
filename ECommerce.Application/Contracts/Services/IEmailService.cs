using ECommerce.Application.DTOs.Email;

namespace ECommerce.Application.Contracts.Services;

public interface IEmailService
{
    Task SendAsync(EmailMessageDto message, CancellationToken cancellationToken = default);
}
