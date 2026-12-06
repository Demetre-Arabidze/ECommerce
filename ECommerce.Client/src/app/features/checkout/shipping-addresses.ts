import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { finalize } from 'rxjs';
import { customerResource } from '../../core/auth/customer-resource';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { AddressDto, CreateAddressDto } from '../addresses/address.models';
import { AddressForm } from '../addresses/address-form';
import { AddressText } from '../addresses/address-text';
import { AddressesApi } from '../addresses/addresses-api';

@Component({
  selector: 'app-shipping-addresses',
  imports: [AddressForm, AddressText, ContentState],
  templateUrl: './shipping-addresses.html',
  styleUrl: './shipping-addresses.scss',
})
export class ShippingAddresses {
  readonly locked = input(false);
  private readonly api = inject(AddressesApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly form = viewChild(AddressForm);
  protected readonly resource = customerResource(signal(true), () => this.api.list());
  protected readonly addresses = computed(() => {
    const state = this.resource.state();
    return state.status === 'loaded' ? state.value : [];
  });
  protected readonly selectedId = linkedSignal({
    source: this.addresses,
    computation: (addresses, previous): number | null =>
      addresses.find((address) => address.id === previous?.value)?.id ??
      addresses.find((address) => address.isDefault)?.id ??
      null,
  });
  protected readonly editor = linkedSignal<
    ReturnType<typeof this.resource.scope>,
    'create' | AddressDto | null
  >({ source: this.resource.scope, computation: () => null });
  protected readonly saving = linkedSignal({
    source: this.resource.scope,
    computation: () => false,
  });
  protected readonly error = linkedSignal<ReturnType<typeof this.resource.scope>, ApiError | null>({
    source: this.resource.scope,
    computation: () => null,
  });
  readonly selected = computed(() => {
    if (this.editor() || this.saving()) return null;
    return this.addresses().find((address) => address.id === this.selectedId()) ?? null;
  });

  invalidate(): void {
    this.selectedId.set(null);
    this.resource.refresh();
  }

  protected edit(value: 'create' | AddressDto | null): void {
    if (this.locked() || this.saving()) return;
    this.error.set(null);
    this.editor.set(value);
    afterNextRender(
      () => {
        if (value) this.form()?.focus();
        else this.focusSelection();
      },
      { injector: this.injector },
    );
  }

  protected save({ isDefault, ...fields }: CreateAddressDto): void {
    const scope = this.resource.scope();
    const editor = this.editor();
    if (!scope || !editor || this.locked() || this.saving()) return;
    this.error.set(null);
    this.saving.set(true);
    const request =
      editor === 'create'
        ? this.api.create({ ...fields, isDefault })
        : this.api.update(editor.id, fields);
    this.resource
      .whileCurrent(scope, request)
      .pipe(
        finalize(() => {
          if (this.resource.scope() === scope) this.saving.set(false);
        }),
      )
      .subscribe({
        next: (saved) => {
          const existing = this.addresses().filter((address) => address.id !== saved.id);
          this.resource.replace(scope, [
            saved,
            ...existing.map((address) =>
              saved.isDefault ? { ...address, isDefault: false } : address,
            ),
          ]);
          this.selectedId.set(saved.id);
          this.editor.set(null);
          afterNextRender(() => this.focusSelection(), { injector: this.injector });
        },
        error: (error: unknown) => {
          if (this.resource.scope() !== scope) return;
          const failure = normalizeHttpError(error);
          if (failure.status === 409) {
            this.resource.refresh();
            this.editor.set(editor);
            this.saving.set(false);
          }
          this.error.set(failure);
        },
      });
  }

  private focusSelection(): void {
    const host = this.host.nativeElement;
    (
      host.querySelector<HTMLInputElement>('input[type=radio]:checked') ??
      host.querySelector<HTMLButtonElement>('.add-address')
    )?.focus();
  }
}
