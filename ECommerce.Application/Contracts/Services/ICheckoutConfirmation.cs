namespace ECommerce.Application.Contracts.Services;

public interface ICheckoutConfirmation
{
    (string Token, DateTimeOffset ExpiresAt) Issue(int userId, string fingerprint);
    string Validate(int userId, string token);
}
