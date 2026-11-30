using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Users
{
    public class UpdateUserProfileDto
    {
        [Required]
        [StringLength(50, MinimumLength = 2)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [StringLength(50, MinimumLength = 2)]
        public string LastName { get; set; } = string.Empty;
    }
}
