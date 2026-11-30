using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;

namespace ECommerce.Infrastructure.Data.Seeder
{
    public static class AdminSeeder
    {
        public static async Task SeedAdminAsync(
            IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();

            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var roleManager = scope.ServiceProvider
                .GetRequiredService<RoleManager<ApplicationRole>>();

            var configuration = scope.ServiceProvider
                .GetRequiredService<IConfiguration>();

            var email = configuration["SeedAdmin:Email"];
            var password = configuration["SeedAdmin:Password"];

            // Don't seed an admin unless both values are configured.
            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password))
            {
                return;
            }

            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                throw new InvalidOperationException(
                    "Admin role does not exist.");
            }

            var user = await userManager.FindByEmailAsync(email);

            if (user != null &&
                !await userManager.IsInRoleAsync(user, "Admin"))
            {
                throw new InvalidOperationException(
                    "The configured admin email already belongs to a non-admin account.");
            }

            if (user == null)
            {
                user = new ApplicationUser
                {
                    FirstName = "System",
                    LastName = "Admin",
                    Email = email,
                    UserName = email,
                    EmailConfirmed = true,
                    IsActive = true
                };

                var result = await userManager.CreateAsync(
                    user, password);

                if (!result.Succeeded)
                {
                    var errors = string.Join(
                        ", ",
                        result.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Admin creation failed: {errors}");
                }
            }

            if (!await userManager.IsInRoleAsync(user, "Admin"))
            {
                var result = await userManager.AddToRoleAsync(
                    user, "Admin");

                if (!result.Succeeded)
                {
                    var errors = string.Join(
                        ", ",
                        result.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Admin role assignment failed: {errors}");
                }
            }
        }
    }
}
