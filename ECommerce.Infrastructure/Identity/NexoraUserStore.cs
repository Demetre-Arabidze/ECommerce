using ECommerce.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Identity;

public sealed class NexoraUserStore(ApplicationDbContext db, IdentityErrorDescriber errors)
    : UserStore<ApplicationUser, ApplicationRole, ApplicationDbContext, int>(db, errors)
{
    public override async Task AddToRoleAsync(ApplicationUser user, string normalizedRoleName, CancellationToken cancellationToken = default)
    {
        await base.AddToRoleAsync(user, normalizedRoleName, cancellationToken);
        // UserManager's subsequent update persists the membership and stamp in the same save.
        await SetSecurityStampAsync(user, Guid.NewGuid().ToString("N"), cancellationToken);
    }

    public override async Task RemoveFromRoleAsync(ApplicationUser user, string normalizedRoleName, CancellationToken cancellationToken = default)
    {
        await base.RemoveFromRoleAsync(user, normalizedRoleName, cancellationToken);
        await SetSecurityStampAsync(user, Guid.NewGuid().ToString("N"), cancellationToken);
    }
}
