using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Auth;
using ECommerce_API.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ECommerce_API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        // POST: api/auth/register
        [HttpPost("register")]
        [EnableRateLimiting(AuthenticationRateLimits.Registration)]
        public async Task<IActionResult> Register(
            [FromBody] RegisterRequestDto request)
        {
            var result = await _authService.RegisterAsync(request);

            return Ok(result);
        }

        // POST: api/auth/login
        [HttpPost("login")]
        [EnableRateLimiting(AuthenticationRateLimits.Login)]
        public async Task<IActionResult> Login(
            [FromBody] LoginRequestDto request)
        {
            var result = await _authService.LoginAsync(request);

            return Ok(result);
        }
    }
}
