using ECommerce.Application.DTOs.Common;
using ECommerce.Application.Exceptions;
using System.Net;
using System.Text.Json;

namespace ECommerce_API.Middlewares
{
    public class ErrorHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ErrorHandlingMiddleware> _logger;

        public ErrorHandlingMiddleware(
            RequestDelegate next,
            ILogger<ErrorHandlingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception exception)
            {
                await HandleExceptionAsync(context, exception);
            }
        }

        private async Task HandleExceptionAsync(
            HttpContext context,
            Exception exception)
        {
            var statusCode = exception switch
            {
                BadRequestException => HttpStatusCode.BadRequest,
                NotFoundException => HttpStatusCode.NotFound,
                ConflictException => HttpStatusCode.Conflict,
                UnauthorizedAccessException => HttpStatusCode.Unauthorized,
                _ => HttpStatusCode.InternalServerError
            };

            if (statusCode == HttpStatusCode.InternalServerError)
            {
                if (HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/api/orders"))
                {
                    _logger.LogError("Checkout request failed ({ExceptionType}).", exception.GetType().Name);
                }
                else
                {
                    _logger.LogError(
                        exception,
                        "An unexpected error occurred while processing {Method} {Path}",
                        context.Request.Method,
                        context.Request.Path);
                }
            }
            else
            {
                _logger.LogWarning(
                    "Request {Method} {Path} failed with status code {StatusCode}: {Message}",
                    context.Request.Method,
                    context.Request.Path,
                    (int)statusCode,
                    exception.Message);
            }

            context.Response.ContentType = "application/json";
            context.Response.StatusCode = (int)statusCode;

            CommonResponseDto response = exception is CheckoutConflictException checkout
                ? new CheckoutError { Code = checkout.Code }
                : new CommonResponseDto();
            response.Message = statusCode == HttpStatusCode.InternalServerError
                ? "An unexpected error occurred."
                : exception.Message;

            await context.Response.WriteAsync(JsonSerializer.Serialize(response, response.GetType()));
        }

        private sealed class CheckoutError : CommonResponseDto
        {
            public required string Code { get; init; }
        }
    }
}
