using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.Services
{
    public class DiscountService : IDiscountService
    {
        private readonly IDiscountRepository _discountRepository;
        private readonly IProductRepository _productRepository;
        private readonly ICategoryRepository _categoryRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public DiscountService(
            IDiscountRepository discountRepository,
            IProductRepository productRepository,
            ICategoryRepository categoryRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper)
        {
            _discountRepository = discountRepository;
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        // GET ALL
        public async Task<IEnumerable<DiscountDto>> GetAllAsync()
        {
            var discounts = await _discountRepository
                .GetAllWithTargetsAsync();

            return _mapper.Map<List<DiscountDto>>(discounts);
        }

        // GET BY ID
        public async Task<DiscountDto> GetByIdAsync(int id)
        {
            var discount = await _discountRepository
                .GetDetailsAsync(id);

            if (discount == null)
            {
                throw new NotFoundException("Discount not found.");
            }

            return _mapper.Map<DiscountDto>(discount);
        }

        // CREATE
        public async Task<DiscountDto> CreateAsync(
            SaveDiscountDto request)
        {
            var discount = new Discount
            {
                CreatedAt = DateTime.UtcNow
            };

            await ExecuteTargetMutationAsync(request, async () =>
            {
                await ApplyValidatedRequestAsync(discount, request, _productRepository, _categoryRepository);
                await _discountRepository.AddAsync(discount);
                await _unitOfWork.SaveChangesAsync();
            });

            return await GetByIdAsync(discount.Id);
        }

        // UPDATE
        public async Task<DiscountDto> UpdateAsync(
            int id,
            SaveDiscountDto request)
        {
            await ExecuteTargetMutationAsync(request, async () =>
            {
                var discount = await _discountRepository.GetByIdAsync(id)
                    ?? throw new NotFoundException("Discount not found.");
                await ApplyValidatedRequestAsync(discount, request, _productRepository, _categoryRepository);
                await _unitOfWork.SaveChangesAsync();
            });

            return await GetByIdAsync(id);
        }

        private Task ExecuteTargetMutationAsync(SaveDiscountDto request, Func<Task> operation) =>
            request.CategoryId.HasValue ? _unitOfWork.ExecuteCategoryMutationAsync(operation) : operation();

        public static async Task ApplyValidatedRequestAsync(Discount discount, SaveDiscountDto request,
            IProductRepository products, ICategoryRepository categories)
        {
            await ValidateRequestAsync(request, products, categories);
            ApplyRequest(discount, request);
        }

        // DELETE
        public async Task DeleteAsync(int id)
        {
            var discount = await _discountRepository
                .GetByIdAsync(id);

            if (discount == null)
            {
                throw new NotFoundException("Discount not found.");
            }

            _discountRepository.Delete(discount);

            await _unitOfWork.SaveChangesAsync();
        }

        // MAP REQUEST TO ENTITY
        private static void ApplyRequest(
            Discount discount,
            SaveDiscountDto request)
        {
            discount.Name = request.Name.Trim();

            discount.Description =
                string.IsNullOrWhiteSpace(request.Description)
                    ? null
                    : request.Description.Trim();

            discount.Type = request.Type;
            discount.Value = request.Value;

            discount.ProductId = request.ProductId;
            discount.CategoryId = request.CategoryId;

            discount.StartDate = request.StartDate!.Value.UtcDateTime;
            discount.EndDate = request.EndDate!.Value.UtcDateTime;

            discount.IsActive = request.IsActive;
        }

        // VALIDATION
        private static async Task ValidateRequestAsync(SaveDiscountDto request,
            IProductRepository products, ICategoryRepository categories)
        {
            var context = new ValidationContext(request);
            var results = new List<ValidationResult>();

            if (!Validator.TryValidateObject(
                request,
                context,
                results,
                validateAllProperties: true))
            {
                throw new BadRequestException(
                    string.Join(" ",
                        results.Select(r => r.ErrorMessage)));
            }

            if (!Enum.IsDefined(request.Type))
            {
                throw new BadRequestException("Invalid discount type.");
            }

            const decimal maxValue = 9999999999999999.99m;

            if (request.Value <= 0 ||
                request.Value > maxValue)
            {
                throw new BadRequestException("Invalid discount value.");
            }

            if (decimal.Round(request.Value, 2) != request.Value)
            {
                throw new BadRequestException("Discount value cannot have more than two decimal places.");
            }

            if (request.Type == DiscountType.Percentage &&
                request.Value > 100)
            {
                throw new BadRequestException("Percentage discount cannot exceed 100%.");
            }

            if (!request.StartDate.HasValue ||
                !request.EndDate.HasValue)
            {
                throw new BadRequestException("Start and end dates are required.");
            }

            if (request.EndDate.Value <= request.StartDate.Value)
            {
                throw new BadRequestException("End date must be later than start date.");
            }

            if (request.ProductId.HasValue &&
                request.CategoryId.HasValue)
            {
                throw new BadRequestException("A discount cannot target both a product and a category.");
            }

            if (request.ProductId.HasValue &&
                !await products.ExistsAsync(
                    request.ProductId.Value))
            {
                throw new NotFoundException("Product not found.");
            }

            if (request.CategoryId.HasValue &&
                !await categories.ExistsAsync(
                    request.CategoryId.Value))
            {
                throw new NotFoundException("Category not found.");
            }
        }
    }
}
