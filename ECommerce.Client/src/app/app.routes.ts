import { inject, isDevMode } from '@angular/core';
import { Router, Routes } from '@angular/router';
import {
  authenticationGuard,
  customerGuard,
  guestGuard,
  staffGuard,
} from './core/auth/auth.guards';
import { customerPaths } from './core/auth/auth-navigation';
import { StorefrontLayout } from './layouts/storefront/storefront-layout';

const availabilityPage = () =>
  import('./features/availability/availability-page').then((page) => page.AvailabilityPage);

const customerPages = {
  wishlist: { heading: 'Wishlist', message: 'Saving products to a wishlist is coming soon.' },
  cart: { heading: 'Cart', message: 'Adding products to your cart is coming soon.' },
  orders: { heading: 'Your orders', message: 'Order history is coming soon.' },
};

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
        title: 'Your account | Nexora',
        canActivate: [authenticationGuard],
        loadComponent: () =>
          import('./features/auth/account-page').then((page) => page.AccountPage),
      },
      {
        path: 'access-denied',
        title: 'Access denied | Nexora',
        loadComponent: () =>
          import('./features/auth/access-denied-page').then((page) => page.AccessDeniedPage),
      },
      ...customerPaths.map((path) => ({
        path,
        title: customerPages[path].heading + ' | Nexora',
        data: { ...customerPages[path], storefront: true },
        canActivate: [customerGuard],
        loadComponent: availabilityPage,
      })),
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
