namespace ECommerce.Domain.Entities
{
    public class Wishlist
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<WishlistItem> Items { get; set; }
            = new List<WishlistItem>();
    }
}
