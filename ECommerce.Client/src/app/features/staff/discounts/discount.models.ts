export enum DiscountType {
  Percentage = 1,
  FixedAmount = 2,
}

export type DiscountTarget = 'store' | 'category' | 'product';
export type PromotionStatus = 'disabled' | 'scheduled' | 'active' | 'expired';
export type DecimalAmount = `${number}`;

export interface SaveDiscountDto {
  readonly name: string;
  readonly description: string | null;
  readonly type: DiscountType;
  // Kept as decimal digits in memory. The API adapter writes a JSON number.
  readonly value: DecimalAmount;
  readonly productId: number | null;
  readonly categoryId: number | null;
  readonly startDate: string;
  readonly endDate: string;
  readonly isActive: boolean;
}

export interface DiscountDto extends SaveDiscountDto {
  readonly id: number;
  readonly productName: string | null;
  readonly categoryName: string | null;
  readonly createdAt: string;
}

export const promotionLabels: Readonly<Record<PromotionStatus, string>> = {
  disabled: 'Disabled',
  scheduled: 'Scheduled',
  active: 'Active',
  expired: 'Expired',
};

export function discountTarget(
  discount: Pick<DiscountDto, 'productId' | 'categoryId'>,
): DiscountTarget {
  return discount.productId !== null
    ? 'product'
    : discount.categoryId !== null
      ? 'category'
      : 'store';
}

export function targetLabel(discount: DiscountDto): string {
  if (discount.productId !== null) return discount.productName || 'Product #' + discount.productId;
  if (discount.categoryId !== null)
    return discount.categoryName || 'Category #' + discount.categoryId;
  return 'Entire store';
}
