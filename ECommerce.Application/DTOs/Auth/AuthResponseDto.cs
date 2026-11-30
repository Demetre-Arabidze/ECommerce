namespace ECommerce.Application.DTOs.Auth
{
    public class AuthResponseDto
    {
        public int UserId { get; set; }

        public string Email { get; set; } = string.Empty;

        public string FirstName { get; set; } = string.Empty;

        public string LastName { get; set; } = string.Empty;

        public IList<string> Roles { get; set; } = new List<string>();

        public string Token { get; set; } = string.Empty;

        public DateTime ExpiresAt { get; set; }
    }
}
