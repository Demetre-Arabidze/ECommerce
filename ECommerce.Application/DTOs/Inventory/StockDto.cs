namespace ECommerce.Application.DTOs.Inventory
{
    public class StockDto
    {
        public int ProductId { get; set; }
        public int Stock { get; set; }
        public int MinimumStock { get; set; }
        public bool IsLowStock { get; set; }
    }
}
