using ECommerce.Application.DTOs.Categories;

namespace ECommerce.Application.Contracts.Services
{
    public interface ICategoryService
    {
        Task<IEnumerable<CategoryDto>> GetAllAsync();

        Task<CategoryDto> GetByIdAsync(int id);

        Task<CategoryDto> CreateAsync(CreateCategoryDto request);

        Task<CategoryDto> UpdateAsync(
            int id,
            UpdateCategoryDto request);

        Task DeleteAsync(int id);
    }
}
