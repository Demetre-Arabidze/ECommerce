using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.Exceptions;
using ECommerce.Infrastructure.Configuration;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ECommerce.Infrastructure.Identity
{
    public class AuthService : IAuthService
    {
        private const string CustomerRole = "Customer";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<ApplicationRole> _roleManager;
        private readonly IJwtTokenService _jwtTokenService;
        private readonly JwtSettings _jwtSettings;

        public AuthService(
            UserManager<ApplicationUser> userManager,
            RoleManager<ApplicationRole> roleManager,
            IJwtTokenService jwtTokenService,
            IOptions<JwtSettings> jwtOptions)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _jwtTokenService = jwtTokenService;
            _jwtSettings = jwtOptions.Value;
        }

        // REGISTER
        public async Task<AuthResponseDto> RegisterAsync(
            RegisterRequestDto request)
        {
            // Check whether the email is already registered.
            var existingUser = await _userManager.FindByEmailAsync(
                request.Email);

            if (existingUser != null)
            {
                throw new ConflictException("An account with this email already exists.");
            }

            // Ensure the Customer role exists.
            if (!await _roleManager.RoleExistsAsync(CustomerRole))
            {
                throw new InvalidOperationException("Customer role has not been created.");
            }

            // Create the user.
            var user = new ApplicationUser
            {
                FirstName = request.FirstName.Trim(),
                LastName = request.LastName.Trim(),
                Email = request.Email.Trim(),
                UserName = request.Email.Trim(),
                CreatedAt = DateTime.UtcNow,
                IsActive = true
            };

            var result = await _userManager.CreateAsync(
                user,
                request.Password);

            if (!result.Succeeded)
            {
                var errors = string.Join(
                    ", ",
                    result.Errors.Select(error => error.Description));
                
                throw new BadRequestException(errors);
            }

            // Assign Customer role.
            var roleResult = await _userManager.AddToRoleAsync(
                user,
                CustomerRole);

            if (!roleResult.Succeeded)
            {
                // Roll back user creation if role assignment fails.
                await _userManager.DeleteAsync(user);

                var errors = string.Join(
                    ", ",
                    roleResult.Errors.Select(error => error.Description));

                throw new InvalidOperationException(errors);
            }

            // Generate JWT.
            var roles = await _userManager.GetRolesAsync(user);

            return CreateAuthResponse(user, roles);
        }

        // LOGIN
        public async Task<AuthResponseDto> LoginAsync(
            LoginRequestDto request)
        {
            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user == null)
            {
                throw new UnauthorizedAccessException("Invalid email or password.");
            }

            if (!user.IsActive)
            {
                throw new UnauthorizedAccessException(
                    "This account has been deactivated.");
            }

            // Verify password.
            var passwordValid = await _userManager.CheckPasswordAsync(
                user,
                request.Password);

            if (!passwordValid)
            {
                throw new UnauthorizedAccessException("Invalid email or password.");
            }

            // Get user roles.
            var roles = await _userManager.GetRolesAsync(user);

            return CreateAuthResponse(user, roles);
        }

        // CREATE AUTH RESPONSE
        private AuthResponseDto CreateAuthResponse(
            ApplicationUser user,
            IList<string> roles)
        {
            var expiresAt = DateTime.UtcNow.AddMinutes(
                _jwtSettings.AccessTokenExpiryMinutes);

            var token = _jwtTokenService.GenerateToken(
                user.Id,
                user.Email!,
                roles);

            return new AuthResponseDto
            {
                UserId = user.Id,
                Email = user.Email!,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Roles = roles,
                Token = token,
                ExpiresAt = expiresAt
            };
        }
    }
}
