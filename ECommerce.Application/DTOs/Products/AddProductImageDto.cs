using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class AddProductImageDto
    {
        private string _imageUrl = string.Empty;

        [Required]
        [MaxLength(500)]
        [CustomValidation(typeof(AddProductImageDto), nameof(ValidateImageUrl))]
        public string ImageUrl
        {
            get => _imageUrl;
            set => _imageUrl = value?.Trim() ?? string.Empty;
        }

        [Range(0, int.MaxValue)]
        public int DisplayOrder { get; set; }

        public static ValidationResult? ValidateImageUrl(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
            string.IsNullOrEmpty(uri.UserInfo)
                ? ValidationResult.Success
                : new ValidationResult("Enter an HTTP or HTTPS image URL without credentials.", [nameof(ImageUrl)]);
    }
}
