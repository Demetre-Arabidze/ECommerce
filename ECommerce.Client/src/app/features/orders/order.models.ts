import { SessionUser } from '../../core/auth/auth.models';
import { UpdateAddressDto } from '../addresses/address.models';

export enum OrderStatus {
  Pending = 1,
  Confirmed = 2,
  Processing = 3,
  Shipped = 4,
  Delivered = 5,
  Cancelled = 6,
}

export enum PaymentStatus {
  Pending = 1,
  Paid = 2,
  Failed = 3,
  Refunded = 4,
}

export enum PaymentMethod {
  CashOnDelivery = 1,
  Card = 2,
}

export interface CreateOrderDto {
  readonly idempotencyKey: string;
  readonly confirmationToken: string;
  readonly addressId: number;
  readonly paymentMethod: PaymentMethod.CashOnDelivery;
  readonly expectedTotalAmount: number;
}

export interface CheckoutLine {
  readonly productId: number;
  readonly productName: string;
  readonly quantity: number;
  readonly unitPrice: number;
  readonly finalUnitPrice: number;
  readonly discountId: number | null;
  readonly discountName: string | null;
  readonly unitDiscountAmount: number;
  readonly totalPrice: number;
  readonly discountAmount: number;
  readonly finalTotalPrice: number;
}

export interface CheckoutPreview {
  readonly purchase: {
    readonly addressId: number;
    readonly shippingAddress: OrderShippingAddressDto;
    readonly paymentMethod: PaymentMethod.CashOnDelivery;
    readonly currency: string;
    readonly items: readonly CheckoutLine[];
    readonly subtotal: number;
    readonly discountAmount: number;
    readonly shippingCost: number;
    readonly taxAmount: number;
    readonly totalAmount: number;
  };
  readonly confirmationToken: string;
  readonly expiresAt: string;
}

export interface OrderSummaryDto {
  readonly id: number;
  readonly userId: number;
  readonly status: OrderStatus;
  readonly paymentStatus: PaymentStatus;
  readonly paymentMethod: PaymentMethod;
  readonly totalAmount: number;
  readonly totalItems: number;
  readonly createdAt: string;
}

export type OrderShippingAddressDto = UpdateAddressDto;

export interface OrderDto extends Omit<OrderSummaryDto, 'totalItems'> {
  readonly subtotal: number;
  readonly shippingCost: number;
  readonly taxAmount: number;
  readonly discountAmount: number;
  readonly shippingAddress: OrderShippingAddressDto;
  readonly updatedAt: string | null;
  readonly items: readonly OrderItemDto[];
}

export interface OrderItemDto {
  readonly id: number;
  readonly productId: number;
  readonly productName: string;
  readonly unitPrice: number;
  readonly quantity: number;
  readonly totalPrice: number;
  readonly discountAmount: number;
  readonly discountName: string | null;
  readonly finalTotalPrice: number;
}

export interface OrderPlacement {
  readonly owner: SessionUser;
  readonly order: OrderDto;
}

export const orderStatusLabels: Readonly<Record<OrderStatus, string>> = {
  [OrderStatus.Pending]: 'Pending',
  [OrderStatus.Confirmed]: 'Confirmed',
  [OrderStatus.Processing]: 'Processing',
  [OrderStatus.Shipped]: 'Shipped',
  [OrderStatus.Delivered]: 'Delivered',
  [OrderStatus.Cancelled]: 'Cancelled',
};

export const paymentStatusLabels: Readonly<Record<PaymentStatus, string>> = {
  [PaymentStatus.Pending]: 'Pending',
  [PaymentStatus.Paid]: 'Paid',
  [PaymentStatus.Failed]: 'Failed',
  [PaymentStatus.Refunded]: 'Refunded',
};

export const paymentMethodLabels: Readonly<Record<PaymentMethod, string>> = {
  [PaymentMethod.CashOnDelivery]: 'Cash on delivery',
  [PaymentMethod.Card]: 'Card',
};

export function orderDateTime(value: string): string {
  // OrderService stores UTC. SQL Server may return the timestamp without an offset.
  return /(?:z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + 'Z';
}
