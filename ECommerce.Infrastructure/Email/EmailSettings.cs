using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using MimeKit;

namespace ECommerce.Infrastructure.Email;

public enum EmailTlsMode
{
    StartTls,
    SslOnConnect,
    None
}

public sealed class EmailSettings : IValidatableObject
{
    public const string SectionName = "Email";

    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string SenderName { get; set; } = "Nexora";
    public string SenderAddress { get; set; } = string.Empty;
    public EmailTlsMode TlsMode { get; set; } = EmailTlsMode.StartTls;
    public bool UseAuthentication { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public int ConnectionTimeoutSeconds { get; set; } = 10;
    public int OperationTimeoutSeconds { get; set; } = 30;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled)
            yield break;

        var host = Host?.Trim();
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
            yield return new ValidationResult("Email host must be a hostname or IP address.", [nameof(Host)]);
        if (Port is < 1 or > 65535)
            yield return new ValidationResult("Email port must be between 1 and 65535.", [nameof(Port)]);
        if (!TryGetMailbox(SenderAddress, out _))
            yield return new ValidationResult("A valid sender email address is required.", [nameof(SenderAddress)]);
        if (SenderName?.IndexOfAny(['\r', '\n']) >= 0)
            yield return new ValidationResult("Sender name must be on one line.", [nameof(SenderName)]);
        if (!Enum.IsDefined(TlsMode))
            yield return new ValidationResult("Select an explicit email TLS mode.", [nameof(TlsMode)]);
        if (TlsMode == EmailTlsMode.None && (UseAuthentication || !IsLoopback(host)))
            yield return new ValidationResult("Email without TLS requires an unauthenticated loopback server.", [nameof(TlsMode)]);
        if (UseAuthentication && (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password)))
            yield return new ValidationResult("SMTP authentication requires a username and password.", [nameof(Username), nameof(Password)]);
        if (ConnectionTimeoutSeconds is < 1 or > 60)
            yield return new ValidationResult("Email connection timeout must be between 1 and 60 seconds.", [nameof(ConnectionTimeoutSeconds)]);
        if (OperationTimeoutSeconds is < 1 or > 120)
            yield return new ValidationResult("Email operation timeout must be between 1 and 120 seconds.", [nameof(OperationTimeoutSeconds)]);
    }

    internal static bool TryGetMailbox(string? value, [NotNullWhen(true)] out MailboxAddress? mailbox)
    {
        mailbox = null;
        var address = value?.Trim();
        if (string.IsNullOrEmpty(address) || address.IndexOfAny(['\r', '\n']) >= 0 ||
            !MailboxAddress.TryParse(address, out mailbox) || mailbox.Address != address)
        {
            return false;
        }

        var separator = address.LastIndexOf('@');
        return separator > 0 && separator < address.Length - 1;
    }

    private static bool IsLoopback(string? host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
}
