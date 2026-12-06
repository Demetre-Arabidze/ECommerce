using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class CreateProductDto : IValidatableObject
    {
        private string _name = string.Empty;
        private string? _description;
        private string? _brand;

        [Required]
        [StringLength(150, MinimumLength = 2)]
        public string Name
        {
            get => _name;
            set => _name = value?.Trim() ?? string.Empty;
        }

        [Required(AllowEmptyStrings = true)]
        [MaxLength(2000)]
        public string? Description
        {
            get => _description;
            set => _description = value?.Trim();
        }

        [Range(typeof(decimal), "0.01", CommerceLimits.MaxProductPriceText,
            ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
        public decimal Price { get; set; }

        [Range(1, int.MaxValue)]
        public int CategoryId { get; set; }

        [MaxLength(100)]
        public string? Brand
        {
            get => _brand;
            set => _brand = value?.Trim();
        }

        [Range(0, int.MaxValue)]
        public int MinimumStock { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (decimal.Round(Price, 2) != Price)
            {
                yield return new ValidationResult(
                    "Product price cannot have more than two decimal places.", [nameof(Price)]);
            }
        }
    }
}
