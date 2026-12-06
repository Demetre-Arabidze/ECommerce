namespace ECommerce.Application.Contracts.Services;

public interface IOrderEmailRecipientLookup
{
    /// <summary>Returns the order owner's eligible account address, or null when notification should be skipped.</summary>
    Task<string?> FindEligibleAddressAsync(int customerId);
}
