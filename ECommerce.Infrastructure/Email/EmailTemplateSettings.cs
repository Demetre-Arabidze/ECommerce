using System.ComponentModel.DataAnnotations;

namespace ECommerce.Infrastructure.Email;

public sealed class EmailTemplateSettings : IValidatableObject
{
    public const string SectionName = "EmailTemplates";

    public string? ApplicationBaseUrl { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(ApplicationBaseUrl) && GetApplicationBaseUri() is null)
        {
            yield return new ValidationResult(
                "The email template application base URL must be an absolute HTTPS URL or a loopback HTTP URL, without credentials, query, or fragment.",
                [nameof(ApplicationBaseUrl)]);
        }
    }

    internal Uri? GetApplicationBaseUri()
    {
        if (ApplicationBaseUrl is null || ApplicationBaseUrl.Any(c => c == '\\' || char.IsControl(c)) ||
            !Uri.TryCreate(ApplicationBaseUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            return null;
        }

        return uri.AbsolutePath.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
    }
}
