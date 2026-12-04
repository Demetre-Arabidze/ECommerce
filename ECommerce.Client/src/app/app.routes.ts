import { inject, isDevMode } from '@angular/core';
import { Router, Routes } from '@angular/router';
import {
  authenticationGuard,
  customerGuard,
  guestGuard,
  staffGuard,
} from './core/auth/auth.guards';
import { StorefrontLayout } from './layouts/storefront/storefront-layout';

const availabilityPage = () =>
  import('./features/availability/availability-page').then((page) => page.AvailabilityPage);

export const routes: Routes = [
  {
    path: 'staff',
    canActivate: [staffGuard],
    canActivateChild: [staffGuard],
    loadChildren: () => import('./layouts/staff/staff.routes').then((staff) => staff.staffRoutes),
  },
  ...(isDevMode()
    ? [
        {
          path: 'dev/api-check',
          title: 'API connectivity | Nexora',
          loadComponent: () =>
            import('./features/api-check/api-check').then((page) => page.ApiCheck),
        },
      ]
    : []),
  {
    path: '',
    component: StorefrontLayout,
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Nexora | Technology for what’s next',
        loadComponent: () => import('./features/home/home').then((page) => page.Home),
      },
      {
        path: 'categories/:id',
        redirectTo: ({ params, queryParams }) =>
          inject(Router).createUrlTree(['/products'], {
            queryParams: { ...queryParams, categoryId: params['id'] },
          }),
      },
      {
        path: 'products',
        title: 'Products | Nexora',
        loadComponent: () =>
          import('./features/catalog/pages/catalog-page').then((page) => page.CatalogPage),
      },
      {
        path: 'products/:id',
        title: 'Product details | Nexora',
        loadComponent: () =>
          import('./features/catalog/pages/product-detail-page').then(
            (page) => page.ProductDetailPage,
          ),
      },
      {
        path: 'login',
        title: 'Sign in | Nexora',
        canActivate: [guestGuard],
        loadComponent: () => import('./features/auth/login-page').then((page) => page.LoginPage),
      },
      {
        path: 'register',
        title: 'Create an account | Nexora',
        canActivate: [guestGuard],
        loadComponent: () =>
          import('./features/auth/register-page').then((page) => page.RegisterPage),
      },
      {
        path: 'account',
        canActivate: [authenticationGuard],
        canActivateChild: [authenticationGuard],
        loadChildren: () =>
          import('./features/account/account.routes').then((area) => area.accountRoutes),
      },
      {
        path: 'access-denied',
        title: 'Access denied | Nexora',
        loadComponent: () =>
          import('./features/auth/access-denied-page').then((page) => page.AccessDeniedPage),
      },
      {
        path: 'cart',
        title: 'Shopping cart | Nexora',
        canActivate: [customerGuard],
        loadComponent: () =>
          import('./features/shopping/cart/cart-page').then((page) => page.CartPage),
      },
      {
        path: 'wishlist',
        title: 'Wishlist | Nexora',
        canActivate: [customerGuard],
        loadComponent: () =>
          import('./features/shopping/wishlist/wishlist-page').then((page) => page.WishlistPage),
      },
      {
        path: 'checkout',
        canActivate: [customerGuard],
        loadChildren: () =>
          import('./features/checkout/checkout.routes').then((module) => module.checkoutRoutes),
      },
      {
        path: 'orders',
        title: 'Your orders | Nexora',
        canActivate: [customerGuard],
        loadComponent: () =>
          import('./features/orders/order-history-page').then((page) => page.OrderHistoryPage),
      },
      {
        path: 'orders/:id/confirmation',
        title: 'Order confirmation | Nexora',
        data: { confirmation: true },
        canActivate: [customerGuard],
        loadComponent: () =>
          import('./features/orders/order-detail-page').then((page) => page.OrderDetailPage),
      },
      {
        path: 'orders/:id',
        title: 'Order details | Nexora',
        canActivate: [customerGuard],
        loadComponent: () =>
          import('./features/orders/order-detail-page').then((page) => page.OrderDetailPage),
      },
      {
        path: '**',
        title: 'Page not found | Nexora',
        data: {
          heading: 'Page not found',
          status: 'This page is unavailable.',
          message: 'Return to the storefront to continue.',
          storefront: true,
        },
        loadComponent: availabilityPage,
      },
    ],
  },
];
