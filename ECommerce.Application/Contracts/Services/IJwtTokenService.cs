namespace ECommerce.Application.Contracts.Services
{
    public interface IJwtTokenService
    {
        string GenerateToken(
            int userId,
            string email,
            IList<string> roles,
            string securityVersion);
    }
}
