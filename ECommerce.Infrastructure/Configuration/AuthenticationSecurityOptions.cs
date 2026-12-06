using System.ComponentModel.DataAnnotations;

namespace ECommerce.Infrastructure.Configuration;

public sealed class AuthenticationSecurityOptions
{
    public const string SectionName = "AuthenticationSecurity";

    [Range(1, 20)]
    public int FailedAttempts { get; init; } = 5;

    [Range(1, 60)]
    public int LockoutMinutes { get; init; } = 5;

    [Range(1, 5000)]
    public int LoginPermitLimit { get; init; } = 20;

    [Range(1, 900)]
    public int LoginWindowSeconds { get; init; } = 60;

    [Range(1, 5000)]
    public int RegistrationPermitLimit { get; init; } = 10;

    [Range(1, 900)]
    public int RegistrationWindowSeconds { get; init; } = 300;
}
