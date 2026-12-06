using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal sealed class ObservedUserManager(
    IUserStore<ApplicationUser> store,
    IOptions<IdentityOptions> options,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IEnumerable<IUserValidator<ApplicationUser>> userValidators,
    IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
    ILookupNormalizer normalizer,
    IdentityErrorDescriber errors,
    IServiceProvider services,
    ILogger<UserManager<ApplicationUser>> logger,
    DatabaseProbes probes,
    ApplicationDbContext db)
    : UserManager<ApplicationUser>(store, options, passwordHasher, userValidators, passwordValidators,
        normalizer, errors, services, logger)
{
    public override async Task<IdentityResult> AddToRoleAsync(ApplicationUser user, string role)
    {
        if (role == "Customer" && user.Email == probes.RegistrationEmail && probes.BeforeCustomerRole is { } fail)
        {
            await fail(db, user.Id);
            return IdentityResult.Failed(new IdentityError
            {
                Code = "TestRoleAssignmentFailure",
                Description = "Synthetic failure assigning Customer role."
            });
        }

        return await base.AddToRoleAsync(user, role);
    }
}
