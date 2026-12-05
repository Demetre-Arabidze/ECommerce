import { DatePipe } from '@angular/common';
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
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable, catchError, filter, map, of, switchMap } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { normalizeHttpError } from '../../../core/http/api-error';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { positiveInt } from '../../catalog/catalog-query';
import { ProductDto } from '../../catalog/product.models';
import { CategoriesApi } from '../../categories/categories-api';
import { categoryRows } from '../categories/category-hierarchy';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { optionalText, requiredText } from '../staff-validation';
import { StaffConfirmationDialog } from '../staff-confirmation-dialog';
import { StaffProductPicker } from '../products/staff-product-picker';
import { decimalCents, validDiscountValue } from './discount-money';
import { DiscountPricePreview } from './discount-price-preview';
import {
  discountTime,
  laterThan,
  localMinute,
  promotionClock,
  promotionStatus,
  sameInstant,
  scheduleTime,
} from './discount-schedule';
import {
  DiscountDto,
  DiscountTarget,
  DiscountType,
  SaveDiscountDto,
  discountTarget,
  targetLabel,
} from './discount.models';
import { DiscountsApi } from './discounts-api';
import { PromotionBadge } from './promotion-badge';

const blank = {
  name: '',
  description: '',
  type: DiscountType.Percentage,
  value: '',
  target: 'store' as DiscountTarget,
  productId: null as number | null,
  categoryId: null as number | null,
  startDate: '',
  endDate: '',
  isActive: true,
};

type Action =
  { readonly kind: 'save'; readonly request: SaveDiscountDto } | { readonly kind: 'delete' };

type Result =
  | { readonly kind: 'saved' | 'changed'; readonly value: DiscountDto }
  | { readonly kind: 'deleted' }
  | { readonly kind: 'check-failed'; readonly message: string };

function sameDiscount(saved: DiscountDto, latest: DiscountDto): boolean {
  return (
    saved.name === latest.name &&
    saved.description === latest.description &&
    saved.type === latest.type &&
    decimalCents(saved.value) === decimalCents(latest.value) &&
    saved.productId === latest.productId &&
    saved.categoryId === latest.categoryId &&
    saved.isActive === latest.isActive &&
    sameInstant(saved.startDate, latest.startDate) &&
    sameInstant(saved.endDate, latest.endDate)
  );
}

@Component({
  selector: 'app-discount-editor',
  imports: [
    ContentState,
    DatePipe,
    StaffConfirmationDialog,
    DiscountPricePreview,
    StaffProductPicker,
    PageHeading,
    PromotionBadge,
    ReactiveFormsModule,
    RouterLink,
    StaffFeedback,
  ],
  templateUrl: './discount-editor.html',
  styleUrl: './discount-editor.scss',
})
export class DiscountEditor {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly auth = inject(AuthService);
  private readonly api = inject(DiscountsApi);
  private readonly categoriesApi = inject(CategoriesApi);
  private readonly builder = inject(FormBuilder);
  private readonly user = staffUser();
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly now = promotionClock();
  protected readonly creating = this.route.snapshot.data['creating'] === true;
  protected readonly id = computed(() => positiveInt(this.params().get('id')) ?? null);
  private readonly scope = computed(() => {
    const owner = this.user();
    const id = this.id();
    return owner && (this.creating || id !== null) ? { owner, id } : null;
  });
  protected readonly detail = staffResource(this.id, (id) => this.api.get(id));
  protected readonly write = staffWrite(this.scope);
  protected readonly canDelete = computed(() => this.auth.roles().includes('Admin'));
  protected readonly type = DiscountType;
  protected readonly zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  protected readonly dateTime = discountTime;
  protected readonly form = this.builder.group({
    name: this.builder.nonNullable.control('', [requiredText(1, 150), Validators.maxLength(150)]),
    description: this.builder.nonNullable.control('', Validators.maxLength(500)),
    type: this.builder.nonNullable.control(DiscountType.Percentage),
    value: this.builder.nonNullable.control(''),
    target: this.builder.nonNullable.control<DiscountTarget>('store'),
    productId: this.builder.control<number | null>(null),
    categoryId: this.builder.control<number | null>(null),
    startDate: this.builder.nonNullable.control(''),
    endDate: this.builder.nonNullable.control(''),
    isActive: this.builder.nonNullable.control(true),
  });
  protected readonly draft = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    {
      initialValue: blank,
    },
  );
  private readonly saved = computed(() => {
    const state = this.detail.state();
    return state.status === 'loaded' ? state.value : null;
  });
  protected readonly effective = computed(() => {
    const saved = this.saved();
    return saved ? promotionStatus(saved, this.now()) : null;
  });
  protected readonly productLabel = linkedSignal({
    source: this.scope,
    computation: (): string | null => null,
  });
  protected readonly pending = linkedSignal({
    source: this.scope,
    computation: (): { action: Action; trigger: HTMLButtonElement } | null => null,
  });
  protected readonly review = linkedSignal({
    source: this.scope,
    computation: (): { message: string; createdName?: string } | null => null,
  });
  protected readonly creationCheck = staffResource(
    computed(() => this.review()?.createdName ?? null),
    () => this.api.list(),
  );
  protected readonly possibleCreations = computed(() => {
    const state = this.creationCheck.state();
    const name = this.review()?.createdName?.toLowerCase();
    return state.status === 'loaded'
      ? state.value.filter((item) => item.name.toLowerCase() === name)
      : [];
  });
  protected readonly categories = staffResource(
    computed(() => (this.draft().target === 'category' && this.scope() ? true : null)),
    () => this.categoriesApi.getAll(),
  );
  protected readonly categoryOptions = computed(() => {
    const state = this.categories.state();
    return state.status === 'loaded' ? categoryRows(state.value) : [];
  });
  protected readonly validValue = computed(() =>
    validDiscountValue(this.draft().value, this.draft().type),
  );
  protected readonly start = computed(() =>
    scheduleTime(this.draft().startDate, this.saved()?.startDate),
  );
  protected readonly end = computed(() =>
    scheduleTime(this.draft().endDate, this.saved()?.endDate),
  );
  protected readonly rangeInvalid = computed(() => {
    const start = this.start().time;
    const end = this.end().time;
    return !!start && !!end && !laterThan(end, start);
  });
  protected readonly targetMissing = computed(() => {
    const { target, productId, categoryId } = this.draft();
    return (
      (target === 'product' && productId === null) || (target === 'category' && categoryId === null)
    );
  });
  protected readonly blocked = computed(() => this.write.blocked() || this.review() !== null);
  protected readonly validationShown = linkedSignal({
    source: this.scope,
    computation: () => false,
  });
  private readonly heading = viewChild<ElementRef<HTMLElement>>('formHeading');

  constructor() {
    effect(() => {
      const scope = this.scope();
      const item = this.saved();
      if (scope && item) {
        this.form.reset({
          ...item,
          description: item.description ?? '',
          target: discountTarget(item),
          startDate: localMinute(item.startDate),
          endDate: localMinute(item.endDate),
        });
        this.productLabel.set(item.productId === null ? null : targetLabel(item));
      } else {
        this.form.reset(blank);
        this.productLabel.set(null);
      }
      this.validationShown.set(false);
    });
  }

  protected clearTarget(): void {
    this.form.patchValue({ productId: null, categoryId: null });
    this.productLabel.set(null);
  }

  protected chooseProduct(product: ProductDto): void {
    this.form.controls.productId.setValue(product.id);
    this.productLabel.set(product.name);
  }

  protected missingCategory(id: number): boolean {
    return !this.categoryOptions().some((row) => row.category.id === id);
  }

  protected categoryName(id: number): string {
    const item = this.saved();
    return item?.categoryId === id ? targetLabel(item) : 'Category #' + id;
  }

  protected prepare(trigger: HTMLButtonElement): void {
    if (this.blocked() || this.pending() || (!this.creating && !this.saved())) return;
    this.validationShown.set(true);
    this.form.markAllAsTouched();
    const value = this.validValue();
    const startDate = this.start().time;
    const endDate = this.end().time;
    if (
      this.form.invalid ||
      !value ||
      !startDate ||
      !endDate ||
      this.rangeInvalid() ||
      this.targetMissing()
    )
      return;
    const { name, description, type, target, productId, categoryId, isActive } =
      this.form.getRawValue();
    this.pending.set({
      trigger,
      action: {
        kind: 'save',
        request: {
          name: name.trim(),
          description: optionalText(description),
          type,
          value,
          isActive,
          productId: target === 'product' ? productId : null,
          categoryId: target === 'category' ? categoryId : null,
          startDate,
          endDate,
        },
      },
    });
  }

  protected delete(trigger: HTMLButtonElement): void {
    if (this.canDelete() && this.saved() && !this.blocked() && !this.pending())
      this.pending.set({ trigger, action: { kind: 'delete' } });
  }

  protected dismiss(): void {
    const trigger = this.pending()?.trigger;
    this.pending.set(null);
    if (trigger) afterNextRender(() => trigger.focus(), { injector: this.injector });
  }

  protected confirm(): void {
    const pending = this.pending();
    const scope = this.scope();
    const detailScope = this.detail.scope();
    if (!pending || !scope || this.blocked()) return;
    const { action } = pending;
    if (action.kind === 'delete' && !this.canDelete()) return;
    this.pending.set(null);
    this.savedNotice.set(false);

    const current = this.saved();
    let request: Observable<Result>;
    if (this.creating && action.kind === 'save') {
      request = this.api.create(action.request).pipe(map((value) => ({ kind: 'saved', value })));
    } else {
      if (!detailScope || !current) return;
      const id = detailScope.key;
      request = this.api.get(id).pipe(
        map((value) => ({ kind: 'read', value }) as const),
        catchError((error: unknown) =>
          of({ kind: 'check-failed', message: normalizeHttpError(error).message } as const),
        ),
        filter(() => this.scope() === scope && this.auth.activeSession()?.user === scope.owner),
        switchMap((result): Observable<Result> => {
          if (result.kind === 'check-failed') return of(result);
          if (!sameDiscount(current, result.value))
            return of({ kind: 'changed', value: result.value });
          return action.kind === 'delete'
            ? this.api.delete(id).pipe(map(() => ({ kind: 'deleted' })))
            : this.api.update(id, action.request).pipe(map((value) => ({ kind: 'saved', value })));
        }),
      );
    }

    this.write.run(
      request,
      null,
      (result) => {
        switch (result.kind) {
          case 'saved':
            if (detailScope) {
              this.detail.replace(detailScope, result.value);
              this.savedNotice.set(true);
            } else {
              void this.router.navigate(['/staff/discounts', result.value.id, 'edit'], {
                replaceUrl: true,
              });
            }
            break;
          case 'deleted':
            void this.router.navigate(['/staff/discounts'], { replaceUrl: true });
            break;
          case 'changed':
            if (detailScope) this.detail.replace(detailScope, result.value);
            this.review.set({
              message:
                'The saved discount changed while this editor was open. Review its latest values before editing again.',
            });
            break;
          case 'check-failed':
            this.review.set({
              message:
                'The latest discount could not be verified before submission. ' + result.message,
            });
            this.detail.refresh();
            break;
        }
        afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
      },
      ({ error, uncertain }) => {
        if (this.creating && action.kind === 'save' && uncertain) {
          this.review.set({
            message:
              'The discount may have been created. Check matching saved discounts before trying again.',
            createdName: action.request.name,
          });
        } else if (
          !this.creating &&
          (uncertain || error.status === 409 || (error.status === 404 && action.kind === 'delete'))
        ) {
          this.review.set({
            message: uncertain
              ? 'The operation may have succeeded. Review the latest discount before making another change.'
              : 'The server rejected this operation. Review the latest discount before continuing.',
          });
          this.detail.refresh();
        }
      },
    );
  }

  protected readonly savedNotice = linkedSignal({ source: this.scope, computation: () => false });
  protected readonly canResume = computed(() =>
    this.creating
      ? this.creationCheck.state().status === 'loaded'
      : this.detail.state().status === 'loaded',
  );

  protected acknowledge(): void {
    if (!this.canResume() || this.write.busy()) return;
    this.review.set(null);
    this.write.reset();
    afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
  }
}
