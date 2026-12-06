using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using MapsterMapper;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.Services
{
    public class CategoryService : ICategoryService
    {
        private readonly ICategoryRepository _categoryRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public CategoryService(
            ICategoryRepository categoryRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper)
        {
            _categoryRepository = categoryRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        // GET ALL
        public async Task<IEnumerable<CategoryDto>> GetAllAsync()
        {
            var categories = await _categoryRepository.GetAllAsync();

            var orderedCategories = categories
                .OrderBy(c => c.Name)
                .ToList();

            return _mapper.Map<List<CategoryDto>>(orderedCategories);
        }

        // GET BY ID
        public async Task<CategoryDto> GetByIdAsync(int id)
        {
            var category = await _categoryRepository.GetByIdAsync(id);

            if (category == null)
            {
                throw new NotFoundException("Category not found.");
            }

            return _mapper.Map<CategoryDto>(category);
        }

        // CREATE
        public async Task<CategoryDto> CreateAsync(
            CreateCategoryDto request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new BadRequestException(
                    "Category name cannot be empty.");
            }

            ValidateImageUrl(request);

            var category = new Category
            {
                Name = request.Name.Trim(),
                Description = request.Description?.Trim(),
                ImageUrl = request.ImageUrl,
                ParentId = request.ParentId
            };

            await _unitOfWork.ExecuteCategoryMutationAsync(async () =>
            {
                await ValidateParentAsync(null, request.ParentId);
                await _categoryRepository.AddAsync(category);
                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<CategoryDto>(category);
        }

        // UPDATE
        public async Task<CategoryDto> UpdateAsync(
            int id,
            UpdateCategoryDto request)
        {
            Category category = null!;

            await _unitOfWork.ExecuteCategoryMutationAsync(async () =>
            {
                category = await _categoryRepository.GetByIdAsync(id)
                    ?? throw new NotFoundException("Category not found.");

                if (string.IsNullOrWhiteSpace(request.Name))
                {
                    throw new BadRequestException(
                        "Category name cannot be empty.");
                }

                ValidateImageUrl(request);
                await ValidateParentAsync(id, request.ParentId);
                category.Name = request.Name.Trim();
                category.Description = request.Description?.Trim();
                category.ImageUrl = request.ImageUrl;
                category.ParentId = request.ParentId;

                _categoryRepository.Update(category);
                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<CategoryDto>(category);
        }

        // DELETE
        public Task DeleteAsync(int id) =>
            _unitOfWork.ExecuteCategoryMutationAsync(async () =>
            {
                var category = await _categoryRepository.GetByIdAsync(id)
                    ?? throw new NotFoundException("Category not found.");

                if (await _categoryRepository.HasSubcategoriesAsync(id))
                {
                    throw new ConflictException(
                        "Cannot delete a category that has subcategories.");
                }

                if (await _categoryRepository.HasProductsAsync(id))
                {
                    throw new ConflictException(
                        "Cannot delete a category that contains products.");
                }

                if (await _categoryRepository.HasDiscountsAsync(id))
                {
                    throw new ConflictException(
                        "Cannot delete a category that is referenced by discounts.");
                }

                _categoryRepository.Delete(category);
                await _unitOfWork.SaveChangesAsync();
            });

        private static void ValidateImageUrl(CreateCategoryDto request)
        {
            var context = new ValidationContext(request) { MemberName = nameof(CreateCategoryDto.ImageUrl) };
            var errors = new List<ValidationResult>();
            if (!Validator.TryValidateProperty(request.ImageUrl, context, errors))
            {
                throw new BadRequestException(string.Join(" ", errors.Select(error => error.ErrorMessage)));
            }
        }

        // VALIDATE CATEGORY HIERARCHY
        private async Task ValidateParentAsync(
            int? categoryId,
            int? parentId)
        {
            var visitedIds = new HashSet<int>();
            int? currentId = parentId;

            while (currentId.HasValue)
            {
                var id = currentId.Value;

                if (id == categoryId)
                {
                    throw new ConflictException(
                        "Circular category relationships are not allowed.");
                }

                if (!visitedIds.Add(id))
                {
                    throw new ConflictException(
                        "The selected parent is already part of a circular category hierarchy.");
                }

                var exists = await _categoryRepository.ExistsAsync(id);

                if (!exists)
                {
                    throw new NotFoundException(
                        "Parent category not found.");
                }

                currentId = await _categoryRepository.GetParentIdAsync(id);
            }
        }
    }
}
