namespace ECommerce.Application.Contracts.Repositories
{
    public interface IUnitOfWork
    {
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

        Task ExecuteInTransactionAsync(Func<Task> operation);

        Task ExecuteCheckoutAsync(int userId, Func<Task> operation);

        Task ExecuteCartMutationAsync(int userId, Func<Task> operation);

        Task ExecuteWishlistMutationAsync(int userId, Func<Task> operation);
    }
}
