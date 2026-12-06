using ECommerce.Application.Contracts.Services;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Email.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Email;

internal sealed class OrderEmailRecipientLookup(ApplicationDbContext db, IOptions<OrderNotificationSettings> notifications,
    IOptions<EmailSettings> smtp, IOptions<EmailOutboxSettings> outbox) : IOrderEmailRecipientLookup
{
    public async Task<string?> FindEligibleAddressAsync(int customerId)
    {
        if (!notifications.Value.CanStage(smtp, outbox))
            return null;

        var email = await db.Users.AsNoTracking()
            .Where(user => user.Id == customerId && user.IsActive && user.EmailConfirmed)
            .Select(user => user.Email)
            .SingleOrDefaultAsync();
        return EmailSettings.TryGetMailbox(email, out var mailbox) ? mailbox.Address : null;
    }
}
