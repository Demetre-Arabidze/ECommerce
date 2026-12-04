import { Routes } from '@angular/router';
import { StaffLayout } from './staff-layout';
import { staffNavigation } from './staff-navigation';

export const staffRoutes: Routes = [
  {
    path: '',
    component: StaffLayout,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        title: 'Dashboard | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/dashboard/dashboard-page').then(
            (page) => page.DashboardPage,
          ),
      },
      {
        path: 'products',
        title: 'Products | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/products/staff-product-list').then(
            (page) => page.StaffProductList,
          ),
      },
      {
        path: 'products/new',
        title: 'New product | Nexora Staff',
        data: { creating: true },
        loadComponent: () =>
          import('../../features/staff/products/staff-product-editor').then(
            (page) => page.StaffProductEditor,
          ),
      },
      {
        path: 'products/:id/edit',
        title: 'Edit product | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/products/staff-product-editor').then(
            (page) => page.StaffProductEditor,
          ),
      },
      {
        path: 'categories',
        title: 'Categories | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/categories/staff-categories-page').then(
            (page) => page.StaffCategoriesPage,
          ),
      },
      {
        path: 'inventory',
        title: 'Inventory | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/inventory/inventory-overview').then(
            (page) => page.InventoryOverview,
          ),
      },
      {
        path: 'inventory/:productId',
        title: 'Product inventory | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/inventory/inventory-detail').then(
            (page) => page.InventoryDetail,
          ),
      },
      {
        path: 'orders',
        title: 'Orders | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/orders/staff-order-list').then(
            (page) => page.StaffOrderList,
          ),
      },
      {
        path: 'orders/:id',
        title: 'Order details | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/orders/staff-order-detail').then(
            (page) => page.StaffOrderDetail,
          ),
      },
      {
        path: 'discounts',
        title: 'Discounts | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/discounts/discount-list').then((page) => page.DiscountList),
      },
      {
        path: 'discounts/new',
        title: 'New discount | Nexora Staff',
        data: { creating: true },
        loadComponent: () =>
          import('../../features/staff/discounts/discount-editor').then(
            (page) => page.DiscountEditor,
          ),
      },
      {
        path: 'discounts/:id/edit',
        title: 'Edit discount | Nexora Staff',
        loadComponent: () =>
          import('../../features/staff/discounts/discount-editor').then(
            (page) => page.DiscountEditor,
          ),
      },
      ...staffNavigation
        .filter(
          (section) =>
            section.path !== 'dashboard' &&
            section.path !== 'products' &&
            section.path !== 'categories' &&
            section.path !== 'inventory' &&
            section.path !== 'orders' &&
            section.path !== 'discounts',
        )
        .map(({ path, name, message }) => ({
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
