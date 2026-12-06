using System.Data;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.Exceptions;
using ECommerce.Infrastructure.Configuration;
using ECommerce.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Identity;

public class AuthService(
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    SignInManager<ApplicationUser> signInManager,
    ApplicationDbContext db,
    IJwtTokenService jwtTokenService,
    AccountSecurityVersion securityVersion,
    IOptions<JwtSettings> jwtOptions) : IAuthService
{
    private const string CustomerRole = "Customer";

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequestDto request)
    {
        var email = request.Email.Trim();
        var normalizedName = userManager.NormalizeName(email)
            ?? throw new InvalidOperationException("The registration username could not be normalized.");
        if (!await roleManager.RoleExistsAsync(CustomerRole))
        {
            throw new InvalidOperationException("Customer role has not been created.");
        }

        var user = new ApplicationUser
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = email,
            UserName = email,
            IsActive = true
        };

        try
        {
            // Identity's scoped stores share this context. Their individual saves remain
            // uncommitted until both the account and its Customer membership are present.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await AcquireRegistrationLockAsync(normalizedName);
            if (await userManager.FindByEmailAsync(email) is not null)
            {
                throw AccountExists();
            }

            var result = await userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
                    or nameof(IdentityErrorDescriber.DuplicateUserName)))
                {
                    throw AccountExists();
                }

                throw new BadRequestException(string.Join(", ", result.Errors.Select(error => error.Description)));
            }

            var roleResult = await userManager.AddToRoleAsync(user, CustomerRole);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Customer role assignment failed ({string.Join(", ", roleResult.Errors.Select(error => error.Code))}).");
            }

            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Public registration uses email as the username. Its existing unique SQL index
            // closes the race after Identity's duplicate checks. Confirm the cause after rollback.
            if (await db.Users.AsNoTracking().AnyAsync(account => account.NormalizedUserName == normalizedName))
            {
                throw AccountExists();
            }

            throw;
        }

        return CreateAuthResponse(user, [CustomerRole]);
    }

    private async Task AcquireRegistrationLockAsync(string normalizedName)
    {
        var resource = "NexoraRegistration:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedName)));
        var status = new SqlParameter("@registrationLockResult", SqlDbType.Int)
        {
            Direction = ParameterDirection.Output
        };
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            EXEC {status} = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 5000
            """);
        if (status.Value is -1)
        {
            throw new ConflictException("Registration is already in progress. Try again shortly.");
        }
        if (status.Value is not int result || result < 0)
        {
            throw new InvalidOperationException("The registration lock could not be acquired.");
        }
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not { IsActive: true }
            || !(await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true)).Succeeded)
        {
            throw new UnauthorizedAccessException("Invalid email or password.");
        }

        return CreateAuthResponse(user, await userManager.GetRolesAsync(user));
    }

    private AuthResponseDto CreateAuthResponse(ApplicationUser user, IList<string> roles)
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(jwtOptions.Value.AccessTokenExpiryMinutes);
        var version = securityVersion.Create(user.Id, user.SecurityStamp ?? string.Empty, roles);

        return new AuthResponseDto
        {
            UserId = user.Id,
            Email = user.Email!,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Roles = roles,
            Token = jwtTokenService.GenerateToken(user.Id, user.Email!, roles, version),
            ExpiresAt = expiresAt
        };
    }

    private static ConflictException AccountExists() => new("An account with this email already exists.");
}
