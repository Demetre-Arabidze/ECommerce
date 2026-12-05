import { DecimalPipe } from '@angular/common';
import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  linkedSignal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideRefreshCw, LucideSearch, LucideStar } from '@lucide/angular';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { positiveInt } from '../../catalog/catalog-query';
import { ProductImage } from '../../catalog/components/product-image';
import { ProductStatus } from '../../catalog/product.models';
import { ManageProductReviewDto } from '../../catalog/reviews/review.models';
import { StaffProductPicker } from '../products/staff-product-picker';
import { StaffProductsApi } from '../products/staff-products-api';
import { StaffConfirmationDialog } from '../staff-confirmation-dialog';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { ModerationAction, ModerationReview } from './moderation-review';
import { StaffReviewQuery, StaffReviewsApi } from './staff-reviews-api';

interface Confirmation {
  readonly kind: ModerationAction;
  readonly id: number;
  readonly trigger: HTMLButtonElement;
}

const actions = {
  hide: {
    label: 'Hide review',
    description:
      'Hiding removes the review from public listings and rating calculations. It stays stored and can be restored.',
    success: 'Review hidden.',
  },
  restore: {
    label: 'Restore review',
    description:
      'Restoring makes the review visible again and includes its rating in the public average.',
    success: 'Review restored.',
  },
  delete: {
    label: 'Delete permanently',
    description:
      'This permanently removes the review and its rating. The deletion cannot be reversed.',
    success: 'Review permanently deleted.',
  },
} as const;

@Component({
  selector: 'app-review-moderation',
  imports: [
    ContentState,
    DecimalPipe,
    LucideRefreshCw,
    LucideSearch,
    LucideStar,
    ModerationReview,
    PageHeading,
    ProductImage,
    RouterLink,
    StaffConfirmationDialog,
    StaffFeedback,
    StaffProductPicker,
  ],
  templateUrl: './review-moderation.html',
  styleUrl: './review-moderation.scss',
})
export class ReviewModeration {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly auth = inject(AuthService);
  private readonly productsApi = inject(StaffProductsApi);
  private readonly api = inject(StaffReviewsApi);
  private readonly owner = staffUser();
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly searchParams = toSignal(this.route.queryParamMap, { requireSync: true });
  private readonly heading = viewChild<ElementRef<HTMLElement>>('reviewListHeading');
  protected readonly rawProductId = computed(() => this.params().get('productId'));
  protected readonly productId = computed(() => positiveInt(this.rawProductId()) ?? null);
  protected readonly visibility = computed(() => {
    const value = this.searchParams().get('isHidden');
    return value === 'true' ? true : value === 'false' ? false : null;
  });
  protected readonly pageNumber = computed(
    () => positiveInt(this.searchParams().get('pageNumber')) ?? 1,
  );
  private readonly scope = computed(() => {
    const owner = this.owner();
    const id = this.productId();
    return owner && id !== null ? { owner, id } : null;
  });
  private readonly query = computed<StaffReviewQuery | null>(() => {
    const productId = this.productId();
    return productId === null
      ? null
      : { productId, isHidden: this.visibility(), pageNumber: this.pageNumber(), pageSize: 10 };
  });
  protected readonly product = staffResource(this.productId, (id) => this.productsApi.get(id));
  protected readonly reviews = staffResource(this.query, (query) => this.api.list(query));
  protected readonly write = staffWrite(this.scope);
  protected readonly pending = linkedSignal({
    source: this.reviews.scope,
    computation: (): Confirmation | null => null,
  });
  protected readonly pickerOpen = linkedSignal({
    source: this.scope,
    computation: () => false,
  });
  protected readonly reconsider = linkedSignal({
    source: this.scope,
    computation: (): string | null => null,
  });
  protected readonly canDelete = computed(() => this.auth.roles().includes('Admin'));
  protected readonly actions = actions;
  protected readonly activeProduct = ProductStatus.Active;
  protected readonly lastPage = computed(() => {
    const state = this.reviews.state();
    return state.status === 'loaded' ? Math.max(1, state.value.totalPages) : null;
  });
  protected readonly ready = computed(() => {
    const last = this.lastPage();
    return this.product.state().status === 'loaded' && last !== null && this.pageNumber() <= last;
  });
  protected readonly blocked = computed(
    () => !this.ready() || this.write.blocked() || this.reconsider() !== null,
  );

  constructor() {
    effect(() => {
      const id = this.productId();
      const last = this.lastPage();
      if (id !== null && last !== null && this.pageNumber() > last) {
        void this.router.navigate(['/staff/reviews', id], {
          queryParams: this.pageParams(last),
          replaceUrl: true,
        });
      }
    });
  }

  protected choose(id: number): void {
    if (!this.owner() || this.write.busy()) return;
    this.pickerOpen.set(false);
    void this.router.navigate(['/staff/reviews', id]);
  }

  protected pageParams(pageNumber: number, isHidden = this.visibility()) {
    return { isHidden, pageNumber: pageNumber === 1 ? null : pageNumber };
  }

  protected refresh(): void {
    if (this.write.busy()) return;
    this.product.refresh();
    this.reviews.refresh();
  }

  protected ask(
    review: ManageProductReviewDto,
    kind: ModerationAction,
    trigger: HTMLButtonElement,
  ): void {
    if (this.blocked() || this.pending() || !this.canApply(review, kind)) return;
    this.pending.set({ kind, id: review.id, trigger });
  }

  protected dismiss(): void {
    const trigger = this.pending()?.trigger;
    this.pending.set(null);
    if (trigger) afterNextRender(() => trigger.focus(), { injector: this.injector });
  }

  protected confirm(): void {
    const action = this.pending();
    const list = this.reviews.state();
    if (!action || this.blocked() || list.status !== 'loaded') return;
    const review = list.value.items.find((item) => item.id === action.id);
    if (!review || !this.canApply(review, action.kind)) return;
    this.pending.set(null);

    const request: Observable<unknown> =
      action.kind === 'delete'
        ? this.api.delete(action.id)
        : this.api.updateVisibility(action.id, { isHidden: action.kind === 'hide' });
    this.write.run(
      request,
      actions[action.kind].success,
      () => {
        this.refreshAfterWrite();
        this.focusHeading();
      },
      ({ error, uncertain }) => {
        if (uncertain || error.status === 409 || error.status === 404) {
          this.reconsider.set(
            uncertain
              ? 'The request may have succeeded. Review the latest reviews and rating before choosing another action.'
              : 'The server rejected the action. Review the latest reviews and rating before continuing.',
          );
          this.refreshAfterWrite();
        }
      },
    );
  }

  protected acknowledge(): void {
    if (!this.ready() || this.write.busy()) return;
    this.reconsider.set(null);
    this.write.reset();
    this.focusHeading();
  }

  private canApply(review: ManageProductReviewDto, kind: ModerationAction): boolean {
    if (review.productId !== this.productId()) return false;
    return kind === 'delete' ? this.canDelete() : review.isHidden === (kind === 'restore');
  }

  private refreshAfterWrite(): void {
    this.product.refresh();
    this.reviews.refresh();
  }

  private focusHeading(): void {
    afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
  }
}
