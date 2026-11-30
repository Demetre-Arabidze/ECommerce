using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Products
{
    public class ProductQueryParameters
    {
        [MaxLength(200)]
        public string? Search { get; set; }

        [Range(1, int.MaxValue)]
        public int? CategoryId { get; set; }

        [MaxLength(100)]
        public string? Brand { get; set; }

        [Range(0, double.MaxValue)]
        public decimal? MinPrice { get; set; }

        [Range(0, double.MaxValue)]
        public decimal? MaxPrice { get; set; }

        public bool? InStock { get; set; }

        public string? SortBy { get; set; }

        [Range(1, int.MaxValue)]
        public int PageNumber { get; set; } = 1;

        [Range(1, 100)]
        public int PageSize { get; set; } = 12;
    }
}
