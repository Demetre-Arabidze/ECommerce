import { Routes } from '@angular/router';
import { StaffLayout } from './staff-layout';
import { staffNavigation } from './staff-navigation';

export const staffRoutes: Routes = [
  {
    path: '',
    component: StaffLayout,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      ...staffNavigation.map(({ path, name, message }) => ({
        path,
        title: name + ' | Nexora Staff',
        data: { heading: name, message },
        loadComponent: () =>
          import('../../features/availability/availability-page').then(
            (page) => page.AvailabilityPage,
          ),
      })),
      {
        path: '**',
        title: 'Page not found | Nexora Staff',
        data: {
          heading: 'Page not found',
          status: 'This staff page is unavailable.',
          message: 'Choose a staff section from the navigation.',
        },
        loadComponent: () =>
          import('../../features/availability/availability-page').then(
            (page) => page.AvailabilityPage,
          ),
      },
    ],
  },
];
