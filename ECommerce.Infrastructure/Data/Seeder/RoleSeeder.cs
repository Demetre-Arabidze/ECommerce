using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Infrastructure.Data.Seeder
{
    public static class RoleSeeder
    {
        public static async Task SeedRolesAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();

            var roleManager = scope.ServiceProvider
                .GetRequiredService<RoleManager<ApplicationRole>>();

            var roles = new[]
            {
            new ApplicationRole
            {
                Name = "Admin",
                Description = "Full access to the platform"
            },
            new ApplicationRole
            {
                Name = "StoreManager",
                Description = "Manages products, inventory and orders"
            },
            new ApplicationRole
            {
                Name = "Customer",
                Description = "Browses products and places orders"
            }
        };

            foreach (var role in roles)
            {
                if (!await roleManager.RoleExistsAsync(role.Name!))
                {
                    var result = await roleManager.CreateAsync(role);

                    if (!result.Succeeded)
                    {
                        var errors = string.Join(
                            ", ",
                            result.Errors.Select(e => e.Description));

                        throw new InvalidOperationException(
                            $"Failed to create role {role.Name}: {errors}");
                    }
                }
            }
        }

    }
}
