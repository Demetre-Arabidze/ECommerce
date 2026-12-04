import { DecimalPipe } from '@angular/common';
import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  LucideArrowDownToLine,
  LucideArrowUpFromLine,
  LucideSlidersHorizontal,
} from '@lucide/angular';
import { StaffConfirm } from '../staff-confirm';
import { integer, maxInt, requiredText } from '../staff-validation';
import { StockOperation } from './inventory.models';

const operations = {
  in: { title: 'Receive stock', label: 'Quantity to add', button: 'Receive stock' },
  out: { title: 'Remove stock', label: 'Quantity to remove', button: 'Review removal' },
  adjust: { title: 'Adjust stock', label: 'New stock level', button: 'Review adjustment' },
} as const;
const reasonLimit = 500;

@Component({
  selector: 'app-stock-operation-form',
  imports: [
    DecimalPipe,
    LucideArrowDownToLine,
    LucideArrowUpFromLine,
    LucideSlidersHorizontal,
    ReactiveFormsModule,
    StaffConfirm,
  ],
  templateUrl: './stock-operation-form.html',
  styleUrl: './stock-operation-form.scss',
})
export class StockOperationForm {
  readonly stock = input.required<number>();
  readonly busy = input(false);
  readonly submitted = output<StockOperation>();

  private readonly builder = inject(FormBuilder);
  private readonly injector = inject(Injector);
  private readonly quantityInput = viewChild<ElementRef<HTMLInputElement>>('quantityInput');
  private trigger: HTMLButtonElement | undefined;
  protected readonly kind = signal<StockOperation['kind'] | null>(null);
  protected readonly confirmation = signal<StockOperation | null>(null);
  protected readonly reasonLimit = reasonLimit;
  protected readonly maxInt = maxInt;
  protected readonly form = this.builder.group({
    quantity: this.builder.control<number | null>(null, integer(0)),
    reason: this.builder.nonNullable.control('', [
      requiredText(1, reasonLimit),
      Validators.maxLength(reasonLimit),
    ]),
  });
  private readonly quantity = toSignal(this.form.controls.quantity.valueChanges, {
    initialValue: null,
  });
  protected readonly operation = computed(() => {
    const kind = this.kind();
    return kind ? operations[kind] : null;
  });
  protected readonly projection = computed(() => {
    const kind = this.kind();
    const amount = this.quantity();
    if (!kind || amount === null || !Number.isInteger(amount) || amount < 0 || amount > maxInt)
      return null;
    const stock = this.stock();
    const next = kind === 'adjust' ? amount : kind === 'in' ? stock + amount : stock - amount;
    return { difference: next - stock, next };
  });
  protected readonly quantityError = computed(() => {
    const kind = this.kind();
    const projection = this.projection();
    if (!projection || (kind !== 'adjust' && this.quantity() === 0))
      return kind === 'adjust'
        ? 'Enter a whole number from zero to 2,147,483,647.'
        : 'Enter a positive whole number up to 2,147,483,647.';
    if (projection.next < 0) return 'Quantity exceeds the current stock.';
    if (projection.next > maxInt) return 'The projected stock exceeds 2,147,483,647.';
    if (projection.difference === 0) return 'Enter a stock level different from the current stock.';
    return null;
  });

  constructor() {
    effect(() => {
      if (this.kind()) this.quantityInput()?.nativeElement.focus();
    });
  }

  protected open(kind: StockOperation['kind'], trigger: HTMLButtonElement): void {
    if (this.busy() || this.confirmation()) return;
    this.trigger = trigger;
    this.form.reset();
    this.kind.set(kind);
    this.quantityInput()?.nativeElement.focus();
  }

  protected close(): void {
    if (this.busy()) return;
    this.confirmation.set(null);
    this.kind.set(null);
    this.trigger?.focus();
  }

  protected prepare(): void {
    const kind = this.kind();
    if (!kind || this.busy() || this.confirmation()) return;
    this.form.markAllAsTouched();
    const { quantity, reason } = this.form.getRawValue();
    if (quantity === null || this.form.invalid || this.quantityError()) return;
    const operation: StockOperation =
      kind === 'adjust'
        ? { kind, request: { newStock: quantity, reason: reason.trim() } }
        : { kind, request: { quantity, reason: reason.trim() } };

    if (kind === 'in') this.submitted.emit(operation);
    else this.confirmation.set(operation);
  }

  protected cancelConfirmation(): void {
    this.confirmation.set(null);
    afterNextRender(() => this.quantityInput()?.nativeElement.focus(), { injector: this.injector });
  }

  protected confirm(): void {
    const operation = this.confirmation();
    if (!operation || this.busy()) return;
    this.confirmation.set(null);
    this.submitted.emit(operation);
  }
}
