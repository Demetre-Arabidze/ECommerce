import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { postAuthDestination } from './auth-navigation';

describe('post-login destinations', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  it.each<readonly [readonly string[], string | null, string]>([
    [['Customer'], '/cart?view=summary#items', '/cart?view=summary#items'],
    [['Customer'], '/staff/orders', '/'],
    [['StoreManager'], '/orders', '/staff/dashboard'],
    [['StoreManager'], '/staff/orders', '/staff/orders'],
    [['Admin', 'Customer'], '/wishlist', '/wishlist'],
    [['Admin'], '/account', '/account'],
    [['Admin'], null, '/staff/dashboard'],
    [['Customer'], '/categories/9', '/categories/9'],
    [['Customer'], '/products?search=phone', '/products?search=phone'],
    [['Customer'], '/products/17', '/products/17'],
    [['Customer'], 'https://example.test/cart', '/'],
    [['Customer'], '//example.test/cart', '/'],
    [['Customer'], '/\\example.test/cart', '/'],
    [['Customer'], '/%2f%2fexample.test', '/'],
    [['Customer'], '/a/../cart', '/'],
    [['Customer'], '/cart(aux:other)', '/'],
    [['Customer'], '/login', '/'],
    [['Customer'], '/unknown', '/'],
    [['Admin'], '/staff/unknown', '/staff/dashboard'],
  ])('returns the intended local route only when permitted', (roles, requested, expected) => {
    const router = TestBed.inject(Router);
    expect(router.serializeUrl(postAuthDestination(router, roles, requested))).toBe(expected);
  });
});
