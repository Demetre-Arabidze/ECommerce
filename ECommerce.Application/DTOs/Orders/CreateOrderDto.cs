using ECommerce.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Orders
{
    public class CreateOrderDto
    {
        [Required]
        [StringLength(36, MinimumLength = 36)]
        public string IdempotencyKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(256)]
        public string ConfirmationToken { get; set; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int AddressId { get; set; }

        [EnumDataType(typeof(PaymentMethod))]
        public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CashOnDelivery;

        [Required]
        [Range(typeof(decimal), "0", CommerceLimits.MaxStoredMoneyText,
            ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
        public decimal? ExpectedTotalAmount { get; set; }
    }
}
