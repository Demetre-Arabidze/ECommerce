import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { productFixture } from '../catalog/product.fixtures';
import { CartDto, CartItemDto } from './cart/cart.models';
import { WishlistDto, WishlistItemDto } from './wishlist/wishlist.models';

export const cartUrl = environment.apiBaseUrl + '/cart';
export const wishlistUrl = environment.apiBaseUrl + '/wishlist';

export const emptyCart: CartDto = {
  id: null,
  items: [],
  totalItems: 0,
  subtotal: 0,
  discountAmount: 0,
  totalPrice: 0,
  checkoutLimitMessage: null,
  canCheckout: false,
};

export const emptyWishlist: WishlistDto = { id: null, items: [], totalItems: 0 };

export function cartLine(overrides: Partial<CartItemDto> = {}): CartItemDto {
  return {
    id: 77,
    productId: 17,
    productName: 'Test headphones',
    imageUrl: null,
    unitPrice: 299,
    quantity: 2,
    availableStock: 4,
    isAvailable: true,
    totalPrice: 598,
    unitDiscountAmount: 50,
    discountName: 'Audio offer',
    finalUnitPrice: 249,
    discountAmount: 100,
    finalTotalPrice: 498,
    hasDiscount: true,
    ...overrides,
  };
}

export function cartResponse(overrides: Partial<CartDto> = {}): CartDto {
  return {
    id: 33,
    items: [cartLine()],
    totalItems: 2,
    subtotal: 598,
    discountAmount: 100,
    totalPrice: 498,
    checkoutLimitMessage: null,
    canCheckout: true,
    ...overrides,
  };
}

export function wishlistItem(overrides: Partial<WishlistItemDto> = {}): WishlistItemDto {
  return {
    id: 88,
    productId: 17,
    productName: 'Test headphones',
    imageUrl: null,
    brand: 'Nexora test brand',
    price: 199.9,
    pricing: productFixture().pricing,
    isActive: true,
    isInStock: true,
    addedAt: '2026-11-10T00:00:00Z',
    ...overrides,
  };
}

export function flushShopping(
  http: HttpTestingController,
  cart = emptyCart,
  wishlist = emptyWishlist,
): void {
  http.expectOne({ method: 'GET', url: cartUrl }).flush(cart);
  http.expectOne({ method: 'GET', url: wishlistUrl }).flush(wishlist);
}
