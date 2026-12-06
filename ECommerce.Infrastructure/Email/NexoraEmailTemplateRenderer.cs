using System.Text.Encodings.Web;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Email;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

public sealed class NexoraEmailTemplateRenderer(IOptions<EmailTemplateSettings> options) : IEmailTemplateRenderer
{
    private readonly Uri? _applicationBaseUri = options.Value.GetApplicationBaseUri();

    public RenderedEmailTemplate RenderNotification(NotificationEmailTemplateData template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (string.IsNullOrWhiteSpace(template.Title) || template.Title.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("The notification title must be on one line.", nameof(template));

        var textSections = new List<string> { template.Title, template.Greeting, template.Message };
        var detailsHtml = string.Empty;
        if (template.Details is { Count: > 0 } details)
        {
            textSections.Add(string.Join('\n', details.Select(detail => $"{detail.Label}: {detail.Value}")));
            var rows = string.Concat(details.Select(detail => $$"""
                <tr>
                  <th scope="row" align="left" valign="top" style="padding:8px 12px;color:#475569;font-size:14px;overflow-wrap:anywhere;">{{EncodeText(detail.Label)}}</th>
                  <td valign="top" style="padding:8px 12px;font-size:14px;overflow-wrap:anywhere;">{{EncodeText(detail.Value)}}</td>
                </tr>
                """));
            detailsHtml = $$"""
                <table width="100%" cellspacing="0" cellpadding="0" style="margin:0 0 24px;background-color:#f1f5f9;table-layout:fixed;">
                  {{rows}}
                </table>
                """;
        }

        var actionHtml = string.Empty;
        if (template.Action is { } action)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(action.Label);
            var url = ResolveActionUrl(action.Path);
            textSections.Add($"{action.Label}: {url}");
            actionHtml = $$"""
                <table role="presentation" cellspacing="0" cellpadding="0" style="margin:0 0 8px;">
                  <tr><td bgcolor="#2563eb" style="border-radius:8px;">
                    <a href="{{HtmlEncoder.Default.Encode(url)}}" style="display:inline-block;border:1px solid #2563eb;border-radius:8px;padding:12px 20px;color:#ffffff;font-size:16px;font-weight:bold;text-decoration:none;">{{EncodeText(action.Label)}}</a>
                  </td></tr>
                </table>
                """;
        }

        textSections.Add("Nexora");

        // The layout is compiled into Infrastructure so it is available in published builds.
        var html = $$"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>{{HtmlEncoder.Default.Encode(template.Title)}}</title>
            </head>
            <body style="margin:0;background-color:#f8fafc;color:#0f172a;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" bgcolor="#f8fafc">
                <tr><td align="center" style="padding:24px 12px;">
                  <!--[if mso]><table role="presentation" width="600" cellspacing="0" cellpadding="0"><tr><td><![endif]-->
                  <table role="presentation" width="100%" cellspacing="0" cellpadding="0" bgcolor="#ffffff" style="width:100%;max-width:600px;border:1px solid #e2e8f0;border-radius:12px;font-family:Arial,'Segoe UI',sans-serif;">
                    <tr><td style="border-top:4px solid #2563eb;padding:16px 24px;color:#1d4ed8;font-size:24px;font-weight:bold;">Nexora</td></tr>
                    <tr><td style="padding:12px 24px 24px;color:#0f172a;font-size:16px;line-height:1.5;overflow-wrap:anywhere;">
                      <h1 style="margin:0 0 16px;font-size:24px;line-height:1.25;">{{HtmlEncoder.Default.Encode(template.Title)}}</h1>
                      <p style="margin:0 0 12px;">{{EncodeText(template.Greeting)}}</p>
                      <p style="margin:0 0 24px;">{{EncodeText(template.Message)}}</p>
                      {{detailsHtml}}
                      {{actionHtml}}
                    </td></tr>
                  </table>
                  <!--[if mso]></td></tr></table><![endif]-->
                </td></tr>
              </table>
            </body>
            </html>
            """;

        return new RenderedEmailTemplate(template.Title, string.Join("\n\n", textSections), html);
    }

    private string ResolveActionUrl(string path)
    {
        var baseUri = _applicationBaseUri ?? throw new InvalidOperationException(
            "Configure EmailTemplates:ApplicationBaseUrl before rendering an email action.");

        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) ||
            path.Any(c => c == '\\' || char.IsControl(c)))
        {
            throw new ArgumentException("The email action must be an application route starting with a single slash.", nameof(path));
        }

        var pathOnly = path.Split('?', '#')[0];
        if (pathOnly.Contains("%2f", StringComparison.OrdinalIgnoreCase) ||
            pathOnly.Contains("%5c", StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(baseUri, "." + path, out var url) ||
            !url.AbsolutePath.StartsWith(baseUri.AbsolutePath, StringComparison.Ordinal))
        {
            throw new ArgumentException("The email action must be a route within the configured application base URL.", nameof(path));
        }

        return url.AbsoluteUri;
    }

    private static string EncodeText(string value) =>
        string.Join("<br>", value.ReplaceLineEndings("\n").Split('\n').Select(HtmlEncoder.Default.Encode));
}
