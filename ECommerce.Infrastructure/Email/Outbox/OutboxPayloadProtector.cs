using System.Security.Cryptography;
using System.Text.Json;
using ECommerce.Application.DTOs.Email;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email.Outbox;

internal sealed class OutboxPayloadProtector(IOptions<EmailOutboxSettings> options)
{
    private const byte Version = 1;
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int HeaderLength = 1 + NonceLength + TagLength;

    internal byte[] Protect(Guid messageId, EmailMessageDto message)
    {
        using var cipher = CreateCipher();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(message);
        try
        {
            var payload = new byte[HeaderLength + plaintext.Length];
            payload[0] = Version;
            var nonce = payload.AsSpan(1, NonceLength);
            RandomNumberGenerator.Fill(nonce);
            cipher.Encrypt(nonce, plaintext, payload.AsSpan(HeaderLength),
                payload.AsSpan(1 + NonceLength, TagLength), messageId.ToByteArray());
            return payload;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    internal EmailMessageDto Unprotect(Guid messageId, byte[]? payload)
    {
        if (payload is null || payload.Length <= HeaderLength || payload[0] != Version)
            throw new CryptographicException("Unreadable email outbox payload.");

        using var cipher = CreateCipher();
        var plaintext = new byte[payload.Length - HeaderLength];
        try
        {
            cipher.Decrypt(payload.AsSpan(1, NonceLength), payload.AsSpan(HeaderLength),
                payload.AsSpan(1 + NonceLength, TagLength), plaintext, messageId.ToByteArray());
            return JsonSerializer.Deserialize<EmailMessageDto>(plaintext)
                ?? throw new JsonException("Missing email outbox payload.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private AesGcm CreateCipher()
    {
        Span<byte> key = stackalloc byte[32];
        try
        {
            if (!options.Value.TryReadKey(key))
                throw new InvalidOperationException("Configure an email outbox encryption key before enqueueing email.");

            return new AesGcm(key, TagLength);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
