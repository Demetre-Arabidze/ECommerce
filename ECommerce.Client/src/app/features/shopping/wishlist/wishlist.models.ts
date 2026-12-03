import { ProductPricingDto } from '../../catalog/product.models';

export interface WishlistDto {
  readonly id: number | null;
  readonly items: readonly WishlistItemDto[];
  readonly totalItems: number;
}

export interface WishlistItemDto {
  readonly id: number;
  readonly productId: number;
  readonly productName: string;
  readonly imageUrl: string | null;
  readonly brand: string | null;
  readonly price: number;
  readonly pricing: ProductPricingDto;
  readonly isInStock: boolean;
  readonly isActive: boolean;
  readonly addedAt: string;
}

export interface WishlistItemExistsDto {
  readonly exists: boolean;
}
