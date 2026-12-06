using ECommerce.Application.DTOs.Email;

namespace ECommerce.Application.Contracts.Services;

public interface IEmailTemplateRenderer
{
    RenderedEmailTemplate RenderNotification(NotificationEmailTemplateData template);
}
