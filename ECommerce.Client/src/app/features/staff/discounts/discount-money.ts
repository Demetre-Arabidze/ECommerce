import { DecimalAmount, DiscountType } from './discount.models';

export function decimalCents(value: string): bigint | null {
  if (!/^\d{1,16}(?:\.\d{1,2})?$/.test(value)) return null;
  const [major, fraction = ''] = value.split('.');
  return BigInt(major) * 100n + BigInt(fraction.padEnd(2, '0'));
}

export function decimalAmount(cents: bigint): DecimalAmount {
  const whole = cents / 100n;
  const fraction = String(cents % 100n).padStart(2, '0');
  return (whole + '.' + fraction) as DecimalAmount;
}

export function validDiscountValue(value: string, type: DiscountType): DecimalAmount | null {
  const cents = decimalCents(value.trim());
  if (cents === null || cents <= 0n || (type === DiscountType.Percentage && cents > 10_000n))
    return null;
  return decimalAmount(cents);
}

export function pricePreview(original: string, value: string, type: DiscountType) {
  const price = decimalCents(original.trim());
  const valid = validDiscountValue(value, type);
  if (price === null || !valid) return null;
  const discount = decimalCents(valid)!;
  // Both inputs are nonnegative. Rounding a half cent up matches AwayFromZero.
  const savings =
    type === DiscountType.Percentage ? (price * discount + 5_000n) / 10_000n : discount;
  const capped = savings > price ? price : savings;
  return { savings: decimalAmount(capped), final: decimalAmount(price - capped) };
}
