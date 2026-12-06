namespace ECommerce.Application.Contracts.Services;

public interface IEmailOutboxProcessor
{
    /// <summary>Processes one available row and returns false when no work is available or processing is disabled.</summary>
    Task<bool> ProcessNextAsync(CancellationToken cancellationToken = default);
}
