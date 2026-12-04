import { OrderDto, OrderStatus, PaymentMethod, PaymentStatus } from '../../orders/order.models';

export interface OrderTransition {
  readonly status: OrderStatus;
  readonly label: string;
}

export type OrderAction =
  { readonly kind: 'status'; readonly transition: OrderTransition } | { readonly kind: 'cancel' };

const nextSteps: Readonly<Partial<Record<OrderStatus, OrderTransition>>> = {
  [OrderStatus.Pending]: { status: OrderStatus.Confirmed, label: 'Confirm order' },
  [OrderStatus.Confirmed]: { status: OrderStatus.Processing, label: 'Start processing' },
  [OrderStatus.Processing]: { status: OrderStatus.Shipped, label: 'Mark as shipped' },
  [OrderStatus.Shipped]: { status: OrderStatus.Delivered, label: 'Mark as delivered' },
};

export function nextOrderStep(order: OrderDto): OrderTransition | undefined {
  if (order.status === OrderStatus.Shipped && order.paymentMethod !== PaymentMethod.CashOnDelivery)
    return undefined;
  return nextSteps[order.status];
}

export function canCancelOrder(order: OrderDto): boolean {
  return (
    (order.status === OrderStatus.Pending ||
      order.status === OrderStatus.Confirmed ||
      order.status === OrderStatus.Processing) &&
    order.paymentStatus !== PaymentStatus.Paid &&
    order.paymentStatus !== PaymentStatus.Refunded
  );
}

export function requiresPaymentConfirmation(order: OrderDto, action: OrderAction): boolean {
  return (
    action.kind === 'status' &&
    action.transition.status === OrderStatus.Delivered &&
    order.paymentMethod === PaymentMethod.CashOnDelivery &&
    order.totalAmount > 0
  );
}
