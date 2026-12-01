import { Routes } from '@angular/router';
import { StorefrontLayout } from './layouts/storefront/storefront-layout';

export const routes: Routes = [
  {
    path: '',
    component: StorefrontLayout,
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'API connectivity | ECommerce',
        loadComponent: () => import('./features/api-check/api-check').then((page) => page.ApiCheck),
      },
    ],
  },
];
