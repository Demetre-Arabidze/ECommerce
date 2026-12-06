using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using ECommerce.Application.DTOs.Common;
using ECommerce.Infrastructure.Configuration;
using Microsoft.AspNetCore.RateLimiting;

namespace ECommerce_API.Authentication;

internal static class AuthenticationRateLimits
{
    internal const string Login = "login";
    internal const string Registration = "registration";

    // Bound memory even when requests arrive from many distinct IP addresses.
    private const int SourceBuckets = 4096;

    internal static IServiceCollection AddAuthenticationRateLimits(
        this IServiceCollection services, AuthenticationSecurityOptions settings) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Login, context => Partition(context, settings.LoginPermitLimit, settings.LoginWindowSeconds));
            options.AddPolicy(Registration, context =>
                Partition(context, settings.RegistrationPermitLimit, settings.RegistrationWindowSeconds));
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Max(1, Math.Ceiling(retry.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                context.HttpContext.Response.ContentType = "application/json";
                await context.HttpContext.Response.WriteAsync(JsonSerializer.Serialize(new CommonResponseDto
                {
                    Success = false,
                    Message = "Too many authentication requests. Try again shortly."
                }), cancellationToken);
            };
        });

    private static RateLimitPartition<int> Partition(HttpContext context, int limit, int seconds)
    {
        var address = context.Connection.RemoteIpAddress?.MapToIPv6();
        var bucket = address is null ? SourceBuckets : HashCode.Combine(address) & (SourceBuckets - 1);
        return RateLimitPartition.GetFixedWindowLimiter(bucket, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromSeconds(seconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    }
}
