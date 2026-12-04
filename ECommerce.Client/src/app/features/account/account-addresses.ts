import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { Observable, finalize } from 'rxjs';
import { customerResource, customerUser } from '../../core/auth/customer-resource';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { AddressForm } from '../addresses/address-form';
import { AddressText } from '../addresses/address-text';
import { AddressesApi } from '../addresses/addresses-api';
import { CreateAddressDto } from '../addresses/address.models';

@Component({
  selector: 'app-account-addresses',
  imports: [AddressForm, AddressText, ContentState, PageHeading],
  templateUrl: './account-addresses.html',
  styleUrl: './account-addresses.scss',
})
export class AccountAddresses {
  private readonly api = inject(AddressesApi);
  private readonly injector = inject(Injector);
  private readonly addButton = viewChild<ElementRef<HTMLButtonElement>>('addButton');
  private readonly heading = viewChild<unknown, ElementRef<HTMLElement>>('heading', {
    read: ElementRef,
  });
  private readonly form = viewChild(AddressForm);
  private readonly keepButton = viewChild<ElementRef<HTMLButtonElement>>('keepButton');
  protected readonly customer = customerUser();
  protected readonly list = customerResource(signal(true), () => this.api.list());
  protected readonly editor = linkedSignal<
    ReturnType<typeof this.list.scope>,
    'create' | number | null
  >({
    source: this.list.scope,
    computation: () => null,
  });
  private readonly editId = computed(() => {
    const editor = this.editor();
    return typeof editor === 'number' ? editor : null;
  });
  protected readonly detail = customerResource(this.editId, (id) => this.api.get(id));
  protected readonly removing = linkedSignal<ReturnType<typeof this.list.scope>, number | null>({
    source: this.list.scope,
    computation: () => null,
  });
  protected readonly busy = linkedSignal({ source: this.list.scope, computation: () => false });
  protected readonly formError = linkedSignal<ReturnType<typeof this.list.scope>, ApiError | null>({
    source: this.list.scope,
    computation: () => null,
  });
  protected readonly notice = linkedSignal<
    ReturnType<typeof this.customer>,
    { error: boolean; message: string } | null
  >({
    source: this.customer,
    computation: () => null,
  });

  constructor() {
    effect(() => this.form()?.focus());
  }

  protected openEditor(mode: 'create' | number): void {
    if (this.busy() || this.list.state().status !== 'loaded') return;
    this.notice.set(null);
    this.formError.set(null);
    this.removing.set(null);
    this.editor.set(mode);
  }

  protected closeEditor(): void {
    if (this.busy()) return;
    this.editor.set(null);
    this.formError.set(null);
    this.focusAdd();
  }

  protected confirmRemove(id: number | null, trigger?: HTMLButtonElement): void {
    if (this.busy()) return;
    this.removing.set(id);
    if (id !== null) {
      afterNextRender(() => this.keepButton()?.nativeElement.focus(), { injector: this.injector });
    } else {
      trigger?.focus();
    }
  }

  protected save({ isDefault, ...fields }: CreateAddressDto): void {
    const mode = this.editor();
    if (mode === null) return;
    const detail = this.detail.state();
    if (mode !== 'create' && (detail.status !== 'loaded' || detail.value.id !== mode)) return;
    const request =
      mode === 'create' ? this.api.create({ ...fields, isDefault }) : this.api.update(mode, fields);
    this.write(request, mode === 'create' ? 'Address added.' : 'Address updated.', true);
  }

  protected setDefault(id: number): void {
    this.write(this.api.setDefault(id), 'Default address updated.');
  }

  protected remove(id: number): void {
    if (this.removing() === id) this.write(this.api.remove(id), 'Address deleted.');
  }

  private write<T>(request: Observable<T>, success: string, editing = false): void {
    const scope = this.list.scope();
    if (!scope || this.busy() || this.list.state().status !== 'loaded') return;
    this.busy.set(true);
    this.notice.set(null);
    this.formError.set(null);
    this.list
      .whileCurrent(scope, request)
      .pipe(
        finalize(() => {
          if (this.list.scope() === scope) this.busy.set(false);
        }),
      )
      .subscribe({
        next: () => {
          this.notice.set({ error: false, message: success });
          this.list.refresh();
          this.heading()?.nativeElement.focus();
        },
        error: (failure: unknown) => {
          if (this.list.scope() !== scope) return;
          const error = normalizeHttpError(failure);
          const status = error.status;
          const uncertain =
            status === null ||
            status === 0 ||
            status === 408 ||
            status >= 500 ||
            (status >= 200 && status < 300);
          if (editing && status === 400) {
            this.formError.set(error);
            return;
          }
          this.notice.set({
            error: true,
            message: uncertain
              ? 'The change could not be confirmed. Check your saved addresses before trying again.'
              : error.message,
          });
          if (uncertain || status === 404 || status === 409) this.list.refresh();
        },
      });
  }

  private focusAdd(): void {
    afterNextRender(() => this.addButton()?.nativeElement.focus(), { injector: this.injector });
  }
}
