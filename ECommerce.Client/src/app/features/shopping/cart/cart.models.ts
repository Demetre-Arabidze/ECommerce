export interface CartDto {
  readonly id: number | null;
  readonly items: readonly CartItemDto[];
  readonly totalItems: number;
  readonly subtotal: number;
  readonly discountAmount: number;
  readonly totalPrice: number;
  readonly checkoutLimitMessage: string | null;
  readonly canCheckout: boolean;
}

export interface CartItemDto {
  readonly id: number;
  readonly productId: number;
  readonly productName: string;
  readonly imageUrl: string | null;
  readonly unitPrice: number;
  readonly quantity: number;
  readonly availableStock: number;
  readonly isAvailable: boolean;
  readonly totalPrice: number;
  readonly unitDiscountAmount: number;
  readonly discountName: string | null;
  readonly finalUnitPrice: number;
  readonly discountAmount: number;
  readonly finalTotalPrice: number;
  readonly hasDiscount: boolean;
}

export interface AddCartItemDto {
  readonly productId: number;
  readonly quantity: number;
}

export interface UpdateCartItemDto {
  readonly quantity: number;
}
