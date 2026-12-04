import { Routes } from '@angular/router';
import { customerGuard } from '../../core/auth/auth.guards';
import { AccountLayout } from './account-layout';

export const accountRoutes: Routes = [
  {
    path: '',
    component: AccountLayout,
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Your account | Nexora',
        loadComponent: () => import('./account-overview').then((page) => page.AccountOverview),
      },
      {
        path: 'profile',
        title: 'Personal information | Nexora',
        loadComponent: () => import('./profile-page').then((page) => page.ProfilePage),
      },
      {
        path: 'addresses',
        title: 'Saved addresses | Nexora',
        canActivate: [customerGuard],
        loadComponent: () => import('./account-addresses').then((page) => page.AccountAddresses),
      },
      {
        path: 'security',
        title: 'Account security | Nexora',
        loadComponent: () => import('./security-page').then((page) => page.SecurityPage),
      },
    ],
  },
];
