using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace ECommerce_API.Authentication;

internal sealed class JwtAccountEvents(JwtAccountValidator validator, ILogger<JwtAccountEvents> logger) : JwtBearerEvents
{
    public override async Task TokenValidated(TokenValidatedContext context)
    {
        try
        {
            if (!await validator.IsValidAsync(context.Principal, context.HttpContext.RequestAborted))
            {
                context.Fail("The account session is no longer valid.");
            }
        }
        catch (Exception exception) when (!context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning("JWT account validation failed ({ExceptionType}).", exception.GetType().Name);
            context.Fail("The account session could not be verified.");
        }
    }
}
