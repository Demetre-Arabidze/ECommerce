using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Products;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using MapsterMapper;

namespace ECommerce.Application.Services
{
    public class ProductService : IProductService
    {
        private readonly IProductRepository _productRepository;
        private readonly IPricingService _pricingService;
        private readonly IProductReviewRepository _reviewRepository;
        private readonly IGenericRepository<Category> _categoryRepository;
        private readonly IGenericRepository<ProductImage> _imageRepository;
        private readonly IGenericRepository<ProductSpecification> _specificationRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public ProductService(
            IProductRepository productRepository,
            IGenericRepository<Category> categoryRepository,
            IGenericRepository<ProductImage> imageRepository,
            IGenericRepository<ProductSpecification> specificationRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper,
            IPricingService pricingService,
            IProductReviewRepository reviewRepository)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _imageRepository = imageRepository;
            _specificationRepository = specificationRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _pricingService = pricingService;
            _reviewRepository = reviewRepository;
        }

        // GET ALL ACTIVE PRODUCTS

        public async Task<PagedResult<ProductDto>> GetAllAsync(ProductQueryParameters parameters)
        {
            ValidateQuery(parameters);
            return await MapProductPageAsync(await _productRepository.GetActiveProductsAsync(parameters));
        }

        public async Task<PagedResult<ProductDto>> GetStaffProductsAsync(StaffProductQueryParameters parameters)
        {
            ValidateQuery(parameters);
            if (parameters.Status is { } status && !Enum.IsDefined(status))
            {
                throw new BadRequestException("Invalid product status.");
            }

            return await MapProductPageAsync(await _productRepository.GetStaffProductsAsync(parameters));
        }

        private static void ValidateQuery(ProductQueryParameters parameters)
        {
            // VALIDATE PAGINATION
            if (parameters.PageNumber < 1)
            {
                throw new BadRequestException("Page number must be greater than zero.");
            }

            if (parameters.PageSize < 1 || parameters.PageSize > 100)
            {
                throw new BadRequestException("Page size must be between 1 and 100.");
            }

            // VALIDATE PRICE RANGE
            if (parameters.MinPrice < 0 || parameters.MaxPrice < 0)
            {
                throw new BadRequestException("Price cannot be negative.");
            }

            if (parameters.MinPrice.HasValue &&
                parameters.MaxPrice.HasValue &&
                parameters.MinPrice.Value > parameters.MaxPrice.Value)
            {
                throw new BadRequestException("Minimum price cannot exceed maximum price.");
            }

            // VALIDATE SORTING
            string[] allowedSortOptions =   
            {
                "priceasc",
                "pricedesc",
                "nameasc",
                "namedesc",
                "newest",
                "oldest"
            };

            if (!string.IsNullOrWhiteSpace(parameters.SortBy) &&
                !allowedSortOptions.Contains(
                    parameters.SortBy.Trim().ToLowerInvariant()))
            {
                throw new BadRequestException("Invalid sorting option.");
            }

        }

        private async Task<PagedResult<ProductDto>> MapProductPageAsync(PagedResult<Product> result)
        {
            var prices = await _pricingService
                .GetPricesAsync(result.Items);

            var ratings = await _reviewRepository
                .GetRatingSummariesAsync(
                    result.Items.Select(p => p.Id));

            var products = _mapper.Map<List<ProductDto>>(
                result.Items);

            foreach (var product in products)
            {
                product.Pricing = prices[product.Id];

                if (ratings.TryGetValue(product.Id, out var rating))
                {
                    product.AverageRating = rating.AverageRating;

                    product.ReviewCount = rating.TotalReviews;
                }
            }

            return new PagedResult<ProductDto>
            {
                Items = products,
                TotalCount = result.TotalCount,
                PageNumber = result.PageNumber,
                PageSize = result.PageSize
            };
        }


        // GET PRODUCT BY ID
        public async Task<ProductDto> GetByIdAsync(int id)
        {
            var product = await _productRepository
                .GetWithCategoryByIdAsync(id);

            if (product == null ||
                product.Status == ProductStatus.Inactive)
            {
                throw new NotFoundException("Product not found.");
            }

            return await MapProductAsync(product);
        }

        public async Task<ProductDto> GetStaffProductByIdAsync(int id)
        {
            var product = await _productRepository.GetReadOnlyByIdAsync(id)
                ?? throw new NotFoundException("Product not found.");
            return await MapProductAsync(product);
        }

        // CREATE PRODUCT
        public async Task<ProductDto> CreateAsync(
            CreateProductDto request)
        {
            ValidateProduct(
                request.Name,
                request.Price,
                request.MinimumStock);

            await ValidateCategoryAsync(request.CategoryId);

            var product = new Product
            {
                Name = request.Name.Trim(),
                Description = request.Description?.Trim(),
                Price = request.Price,
                CategoryId = request.CategoryId,
                Brand = request.Brand?.Trim(),
                Stock = 0,
                MinimumStock = request.MinimumStock,
                Status = ProductStatus.Active,
                CreatedAt = DateTime.UtcNow
            };

            await _productRepository.AddAsync(product);
            await _unitOfWork.SaveChangesAsync();

            // Reload with category information
            var savedProduct = await _productRepository
                .GetReadOnlyByIdAsync(product.Id);

            return await MapProductAsync(savedProduct!);
        }

        // UPDATE PRODUCT
        public async Task<ProductDto> UpdateAsync(
            int id,
            UpdateProductDto request)
        {
            var product = await _productRepository
                .GetWithCategoryByIdAsync(id);

            if (product == null)
            {
                throw new NotFoundException("Product not found.");
            }

            ValidateProduct(
                request.Name,
                request.Price,
                request.MinimumStock);

            if (!Enum.IsDefined(request.Status))
            {
                throw new BadRequestException(
                    "Invalid product status.");
            }

            await ValidateCategoryAsync(request.CategoryId);

            // Update product properties
            product.Name = request.Name.Trim();
            product.Description = request.Description?.Trim();
            product.Price = request.Price;
            product.CategoryId = request.CategoryId;
            product.Brand = request.Brand?.Trim();
            product.MinimumStock = request.MinimumStock;
            product.Status = request.Status;
            product.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync();

            // Read-only query retrieves correct CategoryName
            var updatedProduct = await _productRepository
                .GetReadOnlyByIdAsync(id);

            return await MapProductAsync(updatedProduct!);
        }

        // SOFT DELETE PRODUCT
        public async Task DeleteAsync(int id)
        {
            var product = await _productRepository.GetByIdAsync(id);

            if (product == null)
            {
                throw new NotFoundException("Product not found.");
            }

            product.Status = ProductStatus.Inactive;
            product.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync();
        }

        // VALIDATE CATEGORY
        private async Task ValidateCategoryAsync(int categoryId)
        {
            var exists = await _categoryRepository
                .ExistsAsync(categoryId);

            if (!exists)
            {
                throw new NotFoundException(
                    "Category not found.");
            }
        }
        private async Task ValidateProductExistsAsync(int productId)
        {
            var exists = await _productRepository.ExistsAsync(productId);

            if (!exists)
            {
                throw new NotFoundException("Product not found.");
            }
        }

        private async Task ValidateVisibleProductAsync(int productId)
        {
            var product = await _productRepository.GetByIdAsync(productId);

            if (product == null || product.Status != ProductStatus.Active)
            {
                throw new NotFoundException("Product not found.");
            }
        }

        // VALIDATE PRODUCT DATA
        private static void ValidateProduct(
            string name,
            decimal price,
            int minimumStock)
        {   
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new BadRequestException(
                    "Product name cannot be empty.");
            }

            if (price <= 0)
            {
                throw new BadRequestException(
                    "Product price must be greater than zero.");
            }

            if (minimumStock < 0)
            {
                throw new BadRequestException(
                    "Minimum stock cannot be negative.");
            }
        }

        public Task<IEnumerable<ProductImageDto>> GetImagesAsync(int productId) =>
            ReadImagesAsync(productId, staff: false);

        public Task<IEnumerable<ProductImageDto>> GetStaffImagesAsync(int productId) =>
            ReadImagesAsync(productId, staff: true);

        private async Task<IEnumerable<ProductImageDto>> ReadImagesAsync(int productId, bool staff)
        {
            if (staff)
                await ValidateProductExistsAsync(productId);
            else
                await ValidateVisibleProductAsync(productId);

            var images = await _productRepository.GetImagesAsync(productId);

            return _mapper.Map<List<ProductImageDto>>(images);
        }

        public async Task<ProductImageDto> AddImageAsync(int productId,AddProductImageDto request)
        {
            ProductImage image = null!;

            await _unitOfWork.ExecuteProductImageMutationAsync(productId, async () =>
            {
                await ValidateProductExistsAsync(productId);

                if (string.IsNullOrWhiteSpace(request.ImageUrl))
                {
                    throw new BadRequestException("Image URL cannot be empty.");
                }

                var images = await _productRepository.GetImagesAsync(productId);
                image = new ProductImage
                {
                    ProductId = productId,
                    ImageUrl = request.ImageUrl.Trim(),
                    DisplayOrder = request.DisplayOrder,
                    IsPrimary = images.Count == 0
                };

                await _imageRepository.AddAsync(image);
                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<ProductImageDto>(image);
        }

        public Task SetPrimaryImageAsync(int productId,int imageId) =>
            _unitOfWork.ExecuteProductImageMutationAsync(productId, async () =>
            {
                await ValidateProductExistsAsync(productId);

                var targetImage = await _productRepository.GetImageAsync(productId, imageId)
                    ?? throw new NotFoundException("Product image not found.");

                var images = await _productRepository.GetImagesAsync(productId);
                var currentPrimary = images.SingleOrDefault(image => image.IsPrimary && image.Id != imageId);

                // Clear the filtered unique index entry before assigning it to another row.
                if (currentPrimary != null)
                {
                    currentPrimary.IsPrimary = false;
                    await _unitOfWork.SaveChangesAsync();
                }

                targetImage.IsPrimary = true;
                await _unitOfWork.SaveChangesAsync();
            });

        public Task DeleteImageAsync(int productId,int imageId) =>
            _unitOfWork.ExecuteProductImageMutationAsync(productId, async () =>
            {
                await ValidateProductExistsAsync(productId);

                var image = await _productRepository.GetImageAsync(productId, imageId)
                    ?? throw new NotFoundException("Product image not found.");

                ProductImage? replacement = null;
                if (image.IsPrimary)
                {
                    var images = await _productRepository.GetImagesAsync(productId);
                    replacement = images.Where(i => i.Id != imageId)
                        .OrderBy(i => i.DisplayOrder)
                        .ThenBy(i => i.Id)
                        .FirstOrDefault();
                }

                _imageRepository.Delete(image);
                await _unitOfWork.SaveChangesAsync();

                if (replacement != null)
                {
                    replacement.IsPrimary = true;
                    await _unitOfWork.SaveChangesAsync();
                }
            });

        public Task<IEnumerable<ProductSpecificationDto>> GetSpecificationsAsync(int productId) =>
            ReadSpecificationsAsync(productId, staff: false);

        public Task<IEnumerable<ProductSpecificationDto>> GetStaffSpecificationsAsync(int productId) =>
            ReadSpecificationsAsync(productId, staff: true);

        private async Task<IEnumerable<ProductSpecificationDto>> ReadSpecificationsAsync(int productId, bool staff)
        {
            if (staff)
                await ValidateProductExistsAsync(productId);
            else
                await ValidateVisibleProductAsync(productId);

            var specifications = await _productRepository
                .GetSpecificationsAsync(productId);

            return _mapper.Map<List<ProductSpecificationDto>>(specifications);
        }


        public async Task<ProductSpecificationDto> AddSpecificationAsync(int productId,AddProductSpecificationDto request)
        {
            await ValidateProductExistsAsync(productId);

            ValidateSpecification(request.Name, request.Value);

            var name = request.Name.Trim();
            var value = request.Value.Trim();

            var exists = await _productRepository
                .SpecificationNameExistsAsync(productId, name);

            if (exists)
            {
                throw new ConflictException(
                    "A specification with this name already exists.");
            }

            var specification = new ProductSpecification
            {
                ProductId = productId,
                Name = name,
                Value = value
            };

            await _specificationRepository.AddAsync(specification);

            await _unitOfWork.SaveChangesAsync();

            return _mapper.Map<ProductSpecificationDto>(specification);
        }


        public async Task<ProductSpecificationDto> UpdateSpecificationAsync(int productId,int specificationId,UpdateProductSpecificationDto request)
        {
            await ValidateProductExistsAsync(productId);

            var specification = await _productRepository
                .GetSpecificationAsync(productId, specificationId);

            if (specification == null)
            {
                throw new NotFoundException(
                    "Product specification not found.");
            }

            ValidateSpecification(request.Name, request.Value);

            var name = request.Name.Trim();
            var value = request.Value.Trim();

            var duplicateExists = await _productRepository
                .SpecificationNameExistsAsync(
                    productId,
                    name,
                    specificationId);

            if (duplicateExists)
            {
                throw new ConflictException(
                    "A specification with this name already exists.");
            }

            specification.Name = name;
            specification.Value = value;

            await _unitOfWork.SaveChangesAsync();

            return _mapper.Map<ProductSpecificationDto>(specification);
        }

        public async Task DeleteSpecificationAsync(int productId,int specificationId)
        {
            await ValidateProductExistsAsync(productId);

            var specification = await _productRepository
                .GetSpecificationAsync(productId, specificationId);

            if (specification == null)
            {
                throw new NotFoundException(
                    "Product specification not found.");
            }

            _specificationRepository.Delete(specification);

            await _unitOfWork.SaveChangesAsync();
        }

        private static void ValidateSpecification(string name,string value)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new BadRequestException(
                    "Specification name cannot be empty.");
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new BadRequestException(
                    "Specification value cannot be empty.");
            }

            if (name.Trim().Length > 100 || value.Trim().Length > 500)
            {
                throw new BadRequestException(
                    "Specification name or value exceeds the allowed length.");
            }
        }

        private async Task<ProductDto> MapProductAsync(Product product)
        {
            var dto = _mapper.Map<ProductDto>(product);

            dto.Pricing = await _pricingService
                .GetPriceAsync(product);

            var rating = await _reviewRepository
                .GetRatingSummaryAsync(product.Id);

            dto.AverageRating = rating.AverageRating;
            dto.ReviewCount = rating.TotalReviews;

            return dto;
        }
    }
}
