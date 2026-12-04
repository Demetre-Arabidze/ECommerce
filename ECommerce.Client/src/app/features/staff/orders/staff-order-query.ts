import { ParamMap } from '@angular/router';
import { positiveInt } from '../../catalog/catalog-query';
import {
  OrderStatus,
  PaymentStatus,
  orderStatusLabels,
  paymentStatusLabels,
} from '../../orders/order.models';

export interface StaffOrderQuery {
  readonly userId?: number;
  readonly status?: OrderStatus;
  readonly paymentStatus?: PaymentStatus;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly pageNumber: number;
  readonly pageSize: number;
}

export const orderOptions = Object.entries(orderStatusLabels);
export const paymentOptions = Object.entries(paymentStatusLabels);

export const emptyOrderFilters = {
  userId: '',
  status: '',
  paymentStatus: '',
  fromDate: '',
  toDate: '',
};
export type OrderFilters = typeof emptyOrderFilters;

export function readOrderFilters(params: ParamMap): OrderFilters {
  return {
    userId: params.get('userId') ?? '',
    status: params.get('status') ?? '',
    paymentStatus: params.get('paymentStatus') ?? '',
    fromDate: params.get('fromDate') ?? '',
    toDate: params.get('toDate') ?? '',
  };
}

type ParsedQuery =
  | { readonly query: StaffOrderQuery; readonly error: null }
  | { readonly query: null; readonly error: string };

export function parseOrderQuery(
  filters: OrderFilters,
  pageNumber: string | null = null,
  pageSize: string | null = null,
): ParsedQuery {
  const fail = (error: string): ParsedQuery => ({ query: null, error });
  const page = pageNumber === null ? 1 : positiveInt(pageNumber);
  const size = pageSize === null ? 10 : positiveInt(pageSize, 100);
  if (!page || !size) return fail('Use a positive page number and a page size from 1 to 100.');

  const user = filters.userId.trim();
  const userId = positiveInt(user);
  if (user && !userId) return fail('Enter a positive whole customer user ID up to 2,147,483,647.');

  const status = positiveInt(filters.status);
  if (filters.status && (!status || !Object.hasOwn(orderStatusLabels, status)))
    return fail('Select a valid order status.');
  const paymentStatus = positiveInt(filters.paymentStatus);
  if (
    filters.paymentStatus &&
    (!paymentStatus || !Object.hasOwn(paymentStatusLabels, paymentStatus))
  )
    return fail('Select a valid payment status.');

  const fromDate = filters.fromDate ? localMidnight(filters.fromDate, false) : undefined;
  const toDate = filters.toDate ? localMidnight(filters.toDate, true) : undefined;
  if ((filters.fromDate && !fromDate) || (filters.toDate && !toDate))
    return fail('Enter valid calendar dates within the supported range.');
  if (fromDate && toDate && (filters.fromDate > filters.toDate || fromDate >= toDate))
    return fail('From date must be on or before the through date.');

  return {
    query: { pageNumber: page, pageSize: size, userId, status, paymentStatus, fromDate, toDate },
    error: null,
  };
}

function localMidnight(value: string, followingDay: boolean): string | undefined {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value) || value.startsWith('0000')) return undefined;
  const calendar = new Date(value + 'T00:00:00Z');
  if (!Number.isFinite(calendar.getTime()) || calendar.toISOString().slice(0, 10) !== value)
    return undefined;

  const date = new Date(0);
  date.setHours(0, 0, 0, 0);
  // Advance the local calendar day so DST transitions keep their actual duration.
  date.setFullYear(
    calendar.getUTCFullYear(),
    calendar.getUTCMonth(),
    calendar.getUTCDate() + (followingDay ? 1 : 0),
  );
  const utc = date.toISOString();
  return /^\d{4}-/.test(utc) && !utc.startsWith('0000') ? utc : undefined;
}
