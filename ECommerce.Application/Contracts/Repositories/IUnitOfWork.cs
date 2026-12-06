namespace ECommerce.Application.Contracts.Repositories
{
    public interface IUnitOfWork
    {
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

        Task ExecuteInTransactionAsync(Func<Task> operation);

        Task ExecuteCheckoutAsync(int userId, Func<Task> operation);

        Task ExecuteCartMutationAsync(int userId, Func<Task> operation);

        Task ExecuteWishlistMutationAsync(int userId, Func<Task> operation);

        Task ExecuteOrderMutationAsync(int orderId, Func<Task> operation);

        Task ExecuteInventoryMutationAsync(Func<Task> operation);

        Task ExecuteAddressMutationAsync(int userId, Func<Task> operation);

        Task ExecuteCategoryMutationAsync(Func<Task> operation);

        Task ExecuteProductImageMutationAsync(int productId, Func<Task> operation);
    }
}
