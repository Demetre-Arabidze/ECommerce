export enum ProductStatus {
  Active = 1,
  Inactive = 2,
}

export interface ProductPricingDto {
  readonly originalPrice: number;
  readonly finalPrice: number;
  readonly discountAmount: number;
  readonly discountId: number | null;
  readonly discountName: string | null;
  readonly hasDiscount: boolean;
}

export interface ProductImageDto {
  readonly id: number;
  readonly productId: number;
  readonly imageUrl: string;
  readonly isPrimary: boolean;
  readonly displayOrder: number;
}

export interface ProductSpecificationDto {
  readonly id: number;
  readonly productId: number;
  readonly name: string;
  readonly value: string;
}

export interface ProductDto {
  readonly id: number;
  readonly name: string;
  readonly description: string | null;
  readonly price: number;
  readonly categoryId: number;
  readonly categoryName: string;
  readonly brand: string | null;
  readonly primaryImageUrl: string | null;
  readonly stock: number;
  readonly minimumStock: number;
  readonly averageRating: number;
  readonly reviewCount: number;
  readonly status: ProductStatus;
  readonly createdAt: string;
  readonly updatedAt: string | null;
  readonly specifications: readonly ProductSpecificationDto[];
  readonly pricing: ProductPricingDto;
}

export const productSorts = [
  'newest',
  'oldest',
  'priceasc',
  'pricedesc',
  'nameasc',
  'namedesc',
] as const;
export type ProductSort = (typeof productSorts)[number];

export interface ProductQuery {
  readonly search?: string;
  readonly categoryId?: number;
  readonly brand?: string;
  readonly minPrice?: number;
  readonly maxPrice?: number;
  readonly inStock?: boolean;
  readonly sortBy: ProductSort;
  readonly pageNumber: number;
  readonly pageSize: number;
}
