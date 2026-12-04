import { Component, ElementRef, effect, inject, input, output } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { ApiError } from '../../core/http/api-error';
import { AddressDto, CreateAddressDto, UpdateAddressDto } from './address.models';

const fields = [
  { key: 'recipientName', label: 'Recipient name', max: 150, autocomplete: 'shipping name' },
  { key: 'phoneNumber', label: 'Phone number', max: 30, autocomplete: 'shipping tel' },
  {
    key: 'addressLine',
    label: 'Street address',
    max: 300,
    autocomplete: 'shipping street-address',
  },
  { key: 'city', label: 'City', max: 100, autocomplete: 'shipping address-level2' },
  { key: 'postalCode', label: 'Postal code', max: 20, autocomplete: 'shipping postal-code' },
  { key: 'country', label: 'Country', max: 100, autocomplete: 'shipping country-name' },
] as const satisfies readonly {
  key: keyof UpdateAddressDto;
  label: string;
  max: number;
  autocomplete: string;
}[];

const notBlank: ValidatorFn = (control) =>
  String(control.value).trim() ? null : { required: true };
const phone: ValidatorFn = (control) => {
  const value = String(control.value).replaceAll('+', '').trim();
  const main = value.replace(/(?:ext\.?|x)\s*\p{Nd}+$/iu, '');
  return /\p{Nd}/u.test(main) && /^[\p{Nd}\s.()\-]+$/u.test(main) ? null : { phone: true };
};

@Component({
  selector: 'app-address-form',
  imports: [ReactiveFormsModule],
  templateUrl: './address-form.html',
  styleUrl: './address-form.scss',
})
export class AddressForm {
  readonly initial = input<AddressDto | null>(null);
  readonly busy = input(false);
  readonly error = input<ApiError | null>(null);
  readonly prefix = input('shipping');
  readonly saved = output<CreateAddressDto>();
  readonly cancelled = output<void>();
  protected readonly fields = fields;
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly builder = inject(FormBuilder).nonNullable;
  protected readonly form = this.builder.group({
    recipientName: this.builder.control(''),
    phoneNumber: this.builder.control(''),
    addressLine: this.builder.control(''),
    city: this.builder.control(''),
    postalCode: this.builder.control(''),
    country: this.builder.control(''),
    isDefault: this.builder.control(false),
  });

  constructor() {
    for (const { key, max } of fields) {
      const validators = [notBlank, Validators.maxLength(max)];
      if (key === 'phoneNumber') validators.push(phone);
      this.form.controls[key].setValidators(validators);
      this.form.controls[key].updateValueAndValidity();
    }
    effect(() => this.form.reset(this.initial() ?? undefined));
  }

  focus(): void {
    this.element.nativeElement.querySelector('input')?.focus();
  }

  protected fieldError(key: keyof UpdateAddressDto): string | null {
    const control = this.form.controls[key];
    const api = Object.entries(this.error()?.fieldErrors ?? {}).find(
      ([field]) => field.toLowerCase() === key.toLowerCase(),
    )?.[1][0];
    if (api) return api;
    if (!control.touched) return null;
    if (control.hasError('required')) return 'Enter this field.';
    if (control.hasError('maxlength')) return 'This value is too long.';
    if (control.hasError('phone')) return 'Enter a valid phone number.';
    return null;
  }

  protected submit(): void {
    if (this.busy()) return;
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const value = this.form.getRawValue();
    this.saved.emit({
      recipientName: value.recipientName.trim(),
      phoneNumber: value.phoneNumber.trim(),
      addressLine: value.addressLine.trim(),
      city: value.city.trim(),
      postalCode: value.postalCode.trim(),
      country: value.country.trim(),
      isDefault: value.isDefault,
    });
  }
}
