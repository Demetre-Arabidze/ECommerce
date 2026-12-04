import { toSignal } from '@angular/core/rxjs-interop';
import { map, timer } from 'rxjs';
import { DiscountDto, PromotionStatus } from './discount.models';

export function discountTime(value: string): string {
  // The database columns store UTC DateTime values, sometimes serialized without a suffix.
  return /(?:z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z';
}

function instantTicks(value: string): bigint {
  const normalized = discountTime(value);
  const fraction = /\.(\d+)(?:z|[+-]\d\d:\d\d)$/i.exec(normalized)?.[1] ?? '';
  return BigInt(Date.parse(normalized)) * 10_000n + BigInt(fraction.padEnd(7, '0').slice(3, 7));
}

export function laterThan(end: string, start: string): boolean {
  return instantTicks(end) > instantTicks(start);
}

export function sameInstant(first: string, second: string): boolean {
  return instantTicks(first) === instantTicks(second);
}

export function promotionStatus(discount: DiscountDto, now: number): PromotionStatus {
  if (!discount.isActive) return 'disabled';
  const ticks = BigInt(now) * 10_000n;
  if (ticks < instantTicks(discount.startDate)) return 'scheduled';
  return ticks >= instantTicks(discount.endDate) ? 'expired' : 'active';
}

export function promotionClock() {
  return toSignal(timer(0, 1_000).pipe(map(() => Date.now())), { initialValue: Date.now() });
}

export function localMinute(value: string): string {
  const date = new Date(discountTime(value));
  const pad = (number: number) => String(number).padStart(2, '0');
  return (
    String(date.getFullYear()).padStart(4, '0') +
    '-' +
    pad(date.getMonth() + 1) +
    '-' +
    pad(date.getDate()) +
    'T' +
    pad(date.getHours()) +
    ':' +
    pad(date.getMinutes())
  );
}

type ScheduleTime =
  | { readonly time: string; readonly issue?: never }
  | { readonly time?: never; readonly issue: string };

export function scheduleTime(value: string, original?: string): ScheduleTime {
  if (original && value === localMinute(original)) return { time: discountTime(original) };
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(value) || value.startsWith('0000'))
    return { issue: 'Enter a valid date and time.' };

  const wallTime = Date.parse(value + 'Z');
  if (!Number.isFinite(wallTime) || new Date(wallTime).toISOString().slice(0, 16) !== value)
    return { issue: 'Enter a valid date and time.' };

  // Try the offsets on either side of a clock change. Round trips expose skipped and repeated times.
  const offsets = new Set(
    [-36, 0, 36].map((hours) => new Date(wallTime + hours * 3_600_000).getTimezoneOffset()),
  );
  const candidates = [...offsets]
    .map((offset) => new Date(wallTime + offset * 60_000).toISOString())
    .filter(
      (candidate) =>
        /^\d{4}-/.test(candidate) &&
        !candidate.startsWith('0000') &&
        localMinute(candidate) === value,
    );
  if (candidates.length > 1)
    return {
      issue: 'This time occurs twice when the clocks change. Choose an unambiguous local time.',
    };
  if (!candidates.length)
    return { issue: 'This local time does not exist or is outside the supported range.' };
  return { time: candidates[0] };
}
