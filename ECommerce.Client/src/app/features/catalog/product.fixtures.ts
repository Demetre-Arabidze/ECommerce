import { PagedResult } from '../../shared/models/paged-result';
import { ProductDto, ProductStatus } from './product.models';

export function productFixture(overrides: Partial<ProductDto> = {}): ProductDto {
  return {
    id: 17,
    name: 'Catalog test product',
    description: 'A product description for the test.',
    price: 199.9,
    categoryId: 1,
    categoryName: 'Electronics',
    brand: 'Test brand',
    primaryImageUrl: null,
    stock: 0,
    minimumStock: 2,
    averageRating: 0,
    reviewCount: 0,
    status: ProductStatus.Active,
    createdAt: '2026-11-01T00:00:00Z',
    updatedAt: null,
    specifications: [],
    pricing: {
      originalPrice: 199.9,
      finalPrice: 199.9,
      discountAmount: 0,
      discountId: null,
      discountName: null,
      hasDiscount: false,
    },
    ...overrides,
  };
}

export function productPage(
  items: readonly ProductDto[] = [],
  pageNumber = 1,
  pageSize = 12,
  totalCount = items.length,
): PagedResult<ProductDto> {
  const totalPages = Math.ceil(totalCount / pageSize);
  return {
    items,
    pageNumber,
    pageSize,
    totalCount,
    totalPages,
    hasPreviousPage: pageNumber > 1,
    hasNextPage: pageNumber < totalPages,
  };
}
