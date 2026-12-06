using System.Security.Claims;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Identity;

public sealed class JwtAccountValidator(ApplicationDbContext db, AccountSecurityVersion securityVersion)
{
    public async Task<bool> IsValidAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken)
    {
        var version = principal?.FindFirstValue(AccountSecurityVersion.ClaimType);
        if (version is null || !int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return false;
        }

        var account = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.IsActive)
            .Select(user => new
            {
                user.SecurityStamp,
                Roles = (from membership in db.UserRoles
                         join role in db.Roles on membership.RoleId equals role.Id
                         where membership.UserId == user.Id
                         select role.Name!).ToArray()
            })
            .SingleOrDefaultAsync(cancellationToken);

        return account is not null && !string.IsNullOrEmpty(account.SecurityStamp)
            && securityVersion.Matches(version, userId, account.SecurityStamp, account.Roles)
            && account.Roles.ToHashSet(StringComparer.Ordinal).SetEquals(
                principal!.FindAll(ClaimTypes.Role).Select(claim => claim.Value));
    }
}
