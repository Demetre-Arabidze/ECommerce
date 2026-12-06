using System.Buffers.Binary;
using System.Security.Cryptography;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Exceptions;
using ECommerce.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ECommerce.Infrastructure.Checkout;

public sealed class CheckoutConfirmation(IOptions<JwtSettings> settings, TimeProvider clock) : ICheckoutConfirmation
{
    private const string Prefix = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int PayloadSize = 44;
    private static ReadOnlySpan<byte> Purpose => "Nexora checkout confirmation v1"u8;

    private readonly byte[] _key = HMACSHA256.HashData(Convert.FromBase64String(settings.Value.Secret), Purpose);

    public (string Token, DateTimeOffset ExpiresAt) Issue(int userId, string fingerprint)
    {
        var expiry = clock.GetUtcNow().AddMinutes(10).ToUnixTimeSeconds();
        Span<byte> payload = stackalloc byte[PayloadSize];
        BinaryPrimitives.WriteInt32BigEndian(payload, userId);
        BinaryPrimitives.WriteInt64BigEndian(payload[4..], expiry);
        Convert.FromHexString(fingerprint).CopyTo(payload[12..]);

        var packet = new byte[NonceSize + TagSize + PayloadSize];
        var nonce = packet.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(_key, TagSize);
        cipher.Encrypt(nonce, payload, packet.AsSpan(NonceSize + TagSize), packet.AsSpan(NonceSize, TagSize), Purpose);
        return (Prefix + Base64UrlEncoder.Encode(packet), DateTimeOffset.FromUnixTimeSeconds(expiry));
    }

    public string Validate(int userId, string token)
    {
        if (!token.StartsWith(Prefix, StringComparison.Ordinal)) throw Invalid();
        Span<byte> payload = stackalloc byte[PayloadSize];
        try
        {
            var packet = Base64UrlEncoder.DecodeBytes(token[Prefix.Length..]);
            if (packet.Length != NonceSize + TagSize + PayloadSize
                || Prefix + Base64UrlEncoder.Encode(packet) != token)
            {
                throw Invalid();
            }

            using var cipher = new AesGcm(_key, TagSize);
            cipher.Decrypt(packet.AsSpan(0, NonceSize), packet.AsSpan(NonceSize + TagSize),
                packet.AsSpan(NonceSize, TagSize), payload, Purpose);
        }
        catch (Exception error) when (error is FormatException or CryptographicException or ArgumentException)
        {
            throw Invalid();
        }

        if (BinaryPrimitives.ReadInt32BigEndian(payload) != userId) throw Invalid();
        if (BinaryPrimitives.ReadInt64BigEndian(payload[4..]) <= clock.GetUtcNow().ToUnixTimeSeconds())
        {
            throw new CheckoutConflictException(CheckoutConflictException.ConfirmationExpired,
                "The checkout confirmation expired. Review a new preview before placing your order.");
        }

        return Convert.ToHexString(payload[12..]);
    }

    private static CheckoutConflictException Invalid() => new(CheckoutConflictException.ConfirmationRequired,
        "The checkout confirmation is invalid. Review a new preview before placing your order.");
}
