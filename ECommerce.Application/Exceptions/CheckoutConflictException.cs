namespace ECommerce.Application.Exceptions;

public sealed class CheckoutConflictException(string code, string message) : ConflictException(message)
{
    public const string ConfirmationRequired = "checkout_confirmation_required";
    public const string ConfirmationExpired = "checkout_confirmation_expired";
    public const string IncompatibleKey = "checkout_key_conflict";
    public const string InProgress = "checkout_in_progress";
    public const string Contention = "checkout_contention";

    public string Code { get; } = code;
}
