using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

public sealed class PasswordChangeEmailNotification(IOptions<PasswordChangeNotificationSettings> settings,
    IOptions<EmailSettings> smtp, IOptions<EmailOutboxSettings> outboxSettings,
    IEmailTemplateRenderer templates, IEmailOutbox outbox)
{
    internal string? GetEligibleRecipient(bool emailConfirmed, string? email) =>
        emailConfirmed && settings.Value.CanStage(smtp, outboxSettings) && EmailSettings.TryGetMailbox(email, out var mailbox)
            ? mailbox.Address
            : null;

    internal void Stage(string recipient)
    {
        var rendered = templates.RenderNotification(new NotificationEmailTemplateData(
            "Your Nexora password changed",
            "Hello,",
            "Your Nexora password was changed and previous sign-ins have been revoked. If you made this change, sign in with your new password.\n\n" +
            "If you did not make this change, go to Nexora directly and contact support through a trusted channel. Never share your password.",
            Action: new EmailTemplateAction("Manage account security", "/account/security")));

        outbox.Enqueue($"password-changed:{Guid.NewGuid():N}", new EmailMessageDto(recipient, rendered.Subject, rendered.HtmlBody, IsHtml: true)
        {
            PlainTextAlternative = rendered.PlainTextBody
        });
    }
}
