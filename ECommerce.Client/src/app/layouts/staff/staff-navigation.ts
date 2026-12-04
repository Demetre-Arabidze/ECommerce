import {
  LucideClipboardList,
  LucideLayers3,
  LucideLayoutDashboard,
  LucideMessageSquare,
  LucidePackage,
  LucideTags,
  LucideWarehouse,
} from '@lucide/angular';

export const staffNavigation = [
  {
    path: 'dashboard',
    name: 'Dashboard',
    icon: LucideLayoutDashboard.icon,
  },
  {
    path: 'products',
    name: 'Products',
    icon: LucidePackage.icon,
  },
  {
    path: 'categories',
    name: 'Categories',
    icon: LucideLayers3.icon,
  },
  {
    path: 'inventory',
    name: 'Inventory',
    icon: LucideWarehouse.icon,
    message: 'Stock and inventory tools will be available in Phase 9.3.',
  },
  {
    path: 'orders',
    name: 'Orders',
    icon: LucideClipboardList.icon,
    message: 'Order management will be available in a later phase.',
  },
  {
    path: 'discounts',
    name: 'Discounts',
    icon: LucideTags.icon,
    message: 'Discount management will be available in a later phase.',
  },
  {
    path: 'reviews',
    name: 'Reviews',
    icon: LucideMessageSquare.icon,
    message: 'Review moderation will be available in a later phase.',
  },
] as const;
