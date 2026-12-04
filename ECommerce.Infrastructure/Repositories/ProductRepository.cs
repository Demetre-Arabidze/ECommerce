using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Common;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Repositories
{
    public class ProductRepository : GenericRepository<Product>, IProductRepository
    {
        public ProductRepository(ApplicationDbContext context)
            : base(context)
        {
        }


        public Task<PagedResult<Product>> GetActiveProductsAsync(ProductQueryParameters parameters) =>
            GetProductsAsync(parameters, ProductStatus.Active);

        public Task<PagedResult<Product>> GetStaffProductsAsync(StaffProductQueryParameters parameters) =>
            GetProductsAsync(parameters, parameters.Status);

        private async Task<PagedResult<Product>> GetProductsAsync(
            ProductQueryParameters parameters, ProductStatus? status)
        {
            var query = _context.Products.AsNoTracking();
            if (status.HasValue)
            {
                query = query.Where(p => p.Status == status.Value);
            }

            // SEARCH
            if (!string.IsNullOrWhiteSpace(parameters.Search))
            {
                var search = parameters.Search.Trim();

                query = query.Where(p =>
                    p.Name.Contains(search) ||
                    (p.Description != null &&
                     p.Description.Contains(search)) ||
                    (p.Brand != null &&
                     p.Brand.Contains(search)));
            }

            // CATEGORY FILTER
            if (parameters.CategoryId.HasValue)
            {
                query = query.Where(p =>
                    p.CategoryId == parameters.CategoryId.Value);
            }

            // BRAND FILTER
            if (!string.IsNullOrWhiteSpace(parameters.Brand))
            {
                var brand = parameters.Brand.Trim();

                query = query.Where(p => p.Brand == brand);
            }

            // MINIMUM PRICE
            if (parameters.MinPrice.HasValue)
            {
                query = query.Where(p =>
                    p.Price >= parameters.MinPrice.Value);
            }

            // MAXIMUM PRICE
            if (parameters.MaxPrice.HasValue)
            {
                query = query.Where(p =>
                    p.Price <= parameters.MaxPrice.Value);
            }

            // STOCK AVAILABILITY
            if (parameters.InStock.HasValue)
            {
                query = parameters.InStock.Value
                    ? query.Where(p => p.Stock > 0)
                    : query.Where(p => p.Stock == 0);
            }

            // TOTAL MATCHING PRODUCTS
            var totalCount = await query.CountAsync();

            // SORTING
            query = parameters.SortBy?.Trim().ToLowerInvariant() switch
            {
                "priceasc" => query
                    .OrderBy(p => p.Price)
                    .ThenBy(p => p.Id),

                "pricedesc" => query
                    .OrderByDescending(p => p.Price)
                    .ThenBy(p => p.Id),

                "nameasc" => query
                    .OrderBy(p => p.Name)
                    .ThenBy(p => p.Id),

                "namedesc" => query
                    .OrderByDescending(p => p.Name)
                    .ThenBy(p => p.Id),

                "oldest" => query
                    .OrderBy(p => p.CreatedAt)
                    .ThenBy(p => p.Id),

                _ => query
                    .OrderByDescending(p => p.CreatedAt)
                    .ThenByDescending(p => p.Id)
            };

            // PAGINATION
            long offset = (long)(parameters.PageNumber - 1)
                * parameters.PageSize;

            var products = new List<Product>();

            if (offset < totalCount)
            {
                products = await query
                    .Skip((int)offset)
                    .Take(parameters.PageSize)
                    .Include(p => p.Category)
                    .Include(p => p.Images)
                    .Include(p => p.Specifications)
                    .AsSplitQuery()
                    .ToListAsync();
            }

            return new PagedResult<Product>
            {
                Items = products,
                TotalCount = totalCount,
                PageNumber = parameters.PageNumber,
                PageSize = parameters.PageSize
            };
        }


        public async Task<Product?> GetWithCategoryByIdAsync(int id)
        {
            return await _context.Products
                .Include(p => p.Category)
                .Include(p => p.Images)
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<Product?> GetReadOnlyByIdAsync(int id)
        {
            return await _context.Products
                .AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Category)
                .Include(p => p.Images)
                .Include(p => p.Specifications)
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        // GET PRODUCT IMAGES
        public async Task<IReadOnlyList<ProductImage>> GetImagesAsync(
            int productId)
        {
            return await _context.Set<ProductImage>()
                .Where(i => i.ProductId == productId)
                .OrderByDescending(i => i.IsPrimary)
                .ThenBy(i => i.DisplayOrder)
                .ThenBy(i => i.Id)
                .ToListAsync();
        }

        // GET SPECIFIC PRODUCT IMAGE
        public async Task<ProductImage?> GetImageAsync(
            int productId,
            int imageId)
        {
            return await _context.Set<ProductImage>()
                .FirstOrDefaultAsync(i =>
                    i.ProductId == productId &&
                    i.Id == imageId);
        }

        // GET SPECIFICATIONS
        public async Task<IReadOnlyList<ProductSpecification>> GetSpecificationsAsync(
            int productId)
        {
            return await _context.Set<ProductSpecification>()
                .Where(s => s.ProductId == productId)
                .OrderBy(s => s.Name)
                .ThenBy(s => s.Id)
                .ToListAsync();
        }

        // GET SPECIFIC SPECIFICATION
        public async Task<ProductSpecification?> GetSpecificationAsync(
            int productId,
            int specificationId)
        {
            return await _context.Set<ProductSpecification>()
                .FirstOrDefaultAsync(s =>
                    s.ProductId == productId &&
                    s.Id == specificationId);
        }

        // CHECK DUPLICATE NAME
        public async Task<bool> SpecificationNameExistsAsync(
            int productId,
            string name,
            int? excludeId = null)
        {
            return await _context.Set<ProductSpecification>()
                .AnyAsync(s =>
                    s.ProductId == productId &&
                    s.Name == name &&
                    (!excludeId.HasValue || s.Id != excludeId.Value));
        }
    }
}
