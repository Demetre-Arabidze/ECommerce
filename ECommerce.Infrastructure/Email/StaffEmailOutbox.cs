using System.Security.Cryptography;
using System.Text;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

internal sealed class StaffEmailOutbox(IOptions<StaffNotificationSettings> settings, IEmailTemplateRenderer templates, IEmailOutbox outbox)
{
    internal void Stage(string eventKey, NotificationEmailTemplateData template)
    {
        var rendered = templates.RenderNotification(template);
        foreach (var recipient in settings.Value.GetDistinctRecipients())
        {
            var recipientHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipient.ToUpperInvariant())));
            outbox.Enqueue($"{eventKey}:{recipientHash}",
                new EmailMessageDto(recipient, rendered.Subject, rendered.HtmlBody, IsHtml: true)
                {
                    PlainTextAlternative = rendered.PlainTextBody
                });
        }
    }
}
