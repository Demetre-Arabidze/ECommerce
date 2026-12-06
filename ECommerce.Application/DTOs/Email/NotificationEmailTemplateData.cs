namespace ECommerce.Application.DTOs.Email;

public sealed record NotificationEmailTemplateData(
    string Title,
    string Greeting,
    string Message,
    IReadOnlyList<EmailTemplateDetail>? Details = null,
    EmailTemplateAction? Action = null);

public sealed record EmailTemplateDetail(string Label, string Value);

/// <summary>A link to an application route, such as /products.</summary>
public sealed record EmailTemplateAction(string Label, string Path);

public sealed record RenderedEmailTemplate(string Subject, string PlainTextBody, string HtmlBody);
