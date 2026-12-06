using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Application.Exceptions;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal sealed class FakeEmailService(bool unavailable = false) : IEmailService
{
    public List<EmailMessageDto> Messages { get; } = [];

    public Task SendAsync(EmailMessageDto message, CancellationToken cancellationToken = default)
    {
        Messages.Add(message);
        return unavailable ? Task.FromException(new EmailDeliveryException("Synthetic SMTP unavailable")) : Task.CompletedTask;
    }
}
