using System.Security.Cryptography;
using System.Text.Json;
using ECommerce.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Identity;

public sealed class AccountSecurityVersion(IOptions<JwtSettings> settings)
{
    public const string ClaimType = "nexora_account_version";

    private readonly byte[] _key = HMACSHA256.HashData(
        Convert.FromBase64String(settings.Value.Secret), "Nexora JWT account version v1"u8);

    public string Create(int userId, string securityStamp, IEnumerable<string> roles)
    {
        if (string.IsNullOrEmpty(securityStamp))
        {
            throw new InvalidOperationException("The account has no security stamp.");
        }

        return Convert.ToBase64String(Compute(userId, securityStamp, roles));
    }

    public bool Matches(string version, int userId, string securityStamp, IEnumerable<string> roles)
    {
        Span<byte> supplied = stackalloc byte[32];
        return Convert.TryFromBase64String(version, supplied, out var length)
            && length == supplied.Length
            && CryptographicOperations.FixedTimeEquals(supplied, Compute(userId, securityStamp, roles));
    }

    private byte[] Compute(int userId, string securityStamp, IEnumerable<string> roles) =>
        HMACSHA256.HashData(_key, JsonSerializer.SerializeToUtf8Bytes(
            new { userId, securityStamp, Roles = roles.Order(StringComparer.Ordinal).ToArray() }));
}
