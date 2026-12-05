import { Router, UrlTree } from '@angular/router';
import { CUSTOMER_ROLES, STAFF_ROLES, hasAnyRole } from './auth.models';

export const customerPaths = ['cart', 'wishlist', 'checkout', 'orders'] as const;
export const staffPaths = [
  'dashboard',
  'products',
  'categories',
  'inventory',
  'orders',
  'discounts',
  'reviews',
] as const;

type Access = 'public' | 'account' | 'customer' | 'staff';

function cleanPath(url: string): string {
  return url.split(/[?#]/, 1)[0].replace(/\/$/, '');
}

function accessFor(url: string): Access | null {
  if (!/^\/(?!\/)/.test(url) || /[\\\u0000-\u001F\u007F]/.test(url)) {
    return null;
  }

  const path = cleanPath(url);
  if (path === '' || path === '/products' || /^\/(?:categories|products)\/-?\d+$/.test(path)) {
    return 'public';
  }
  if (path === '/account' || path === '/account/profile' || path === '/account/security') {
    return 'account';
  }
  if (
    customerPaths.some((item) => path === '/' + item) ||
    path === '/account/addresses' ||
    /^\/orders\/\d+(?:\/confirmation)?$/.test(path)
  ) {
    return 'customer';
  }
  if (
    path === '/staff' ||
    staffPaths.some((item) => path === '/staff/' + item) ||
    /^\/staff\/(?:products|discounts)\/(?:new|\d+\/edit)$/.test(path) ||
    /^\/staff\/(?:inventory|orders|reviews)\/\d+$/.test(path)
  ) {
    return 'staff';
  }
  return null;
}

export function requiresSession(url: string): boolean {
  const access = accessFor(url);
  return access !== null && access !== 'public';
}

export function isGuestPage(url: string): boolean {
  const path = cleanPath(url);
  return path === '/login' || path === '/register';
}

export function loginDestination(router: Router, requested: string): UrlTree {
  return router.createUrlTree(['/login'], {
    queryParams: accessFor(requested) ? { returnUrl: requested } : {},
  });
}

export function postAuthDestination(
  router: Router,
  roles: readonly string[],
  requested: string | null,
): UrlTree {
  const staff = hasAnyRole(roles, STAFF_ROLES);
  const customer = hasAnyRole(roles, CUSTOMER_ROLES);

  if (requested) {
    const access = accessFor(requested);
    if (
      access === 'public' ||
      access === 'account' ||
      (access === 'staff' && staff) ||
      (access === 'customer' && customer)
    ) {
      return router.parseUrl(requested);
    }
  }

  return router.createUrlTree(staff ? ['/staff', 'dashboard'] : ['/']);
}
