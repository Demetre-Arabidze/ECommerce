import { Routes } from '@angular/router';
import { CheckoutPage, checkoutSubmissionGuard } from './checkout-page';

export const checkoutRoutes: Routes = [
  {
    path: '',
    title: 'Checkout | Nexora',
    component: CheckoutPage,
    canDeactivate: [checkoutSubmissionGuard],
  },
];
