import { Component, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import {
  EMPTY,
  Observable,
  Subject,
  catchError,
  combineLatest,
  exhaustMap,
  finalize,
  forkJoin,
  map,
  of,
  startWith,
  switchMap,
  tap,
} from 'rxjs';
import { SessionUser } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../../core/http/api-error';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { CatalogResult, catalogResult } from '../catalog-result';
import { ReviewEditor } from './review-editor';
import { ManageProductReviewDto, ReviewEligibility, SaveProductReviewDto } from './review.models';
import { ReviewStars } from './review-stars';
import { ReviewsApi } from './reviews-api';

interface ReviewerScope {
  readonly productId: number;
  readonly user: SessionUser;
}

interface PersonalReview {
  readonly eligibility: ReviewEligibility;
  readonly mine: ManageProductReviewDto | null;
}

type Mutation =
  | {
      readonly scope: ReviewerScope;
      readonly type: 'create' | 'edit';
      readonly body: SaveProductReviewDto;
    }
  | { readonly scope: ReviewerScope; readonly type: 'delete' };

interface Feedback {
  readonly scope: ReviewerScope;
  readonly message?: string;
  readonly error?: ApiError;
}

@Component({
  selector: 'app-customer-review-panel',
  imports: [ContentState, ReviewEditor, ReviewStars, RouterLink],
  templateUrl: './customer-review-panel.html',
  styleUrl: './customer-review-panel.scss',
})
export class CustomerReviewPanel {
  readonly productId = input.required<number>();
  readonly reviewChanged = output<void>();

  protected readonly auth = inject(AuthService);
  private readonly api = inject(ReviewsApi);
  private readonly refresh = new Subject<void>();
  private readonly commands = new Subject<Mutation>();
  private readonly activeMutation = signal<Mutation | null>(null);
  private readonly panelMode = signal<{ scope: ReviewerScope; kind: 'edit' | 'delete' } | null>(
    null,
  );
  private readonly lastFeedback = signal<Feedback | null>(null);

  private readonly scope = computed<ReviewerScope | null>(() => {
    const user = this.auth.user();
    return user && this.auth.hasCustomerAccess() ? { user, productId: this.productId() } : null;
  });
  private readonly scopeChanges = toObservable(this.scope);
  private readonly scopedState = toSignal(
    combineLatest([this.scopeChanges, this.refresh.pipe(startWith(undefined))]).pipe(
      switchMap(([scope]) => {
        if (!scope || this.auth.activeSession()?.user !== scope.user) return of(null);
        return catalogResult(
          forkJoin({
            eligibility: this.api.canReview(scope.productId),
            mine: this.api.getMine(scope.productId),
          }),
        ).pipe(map((state) => ({ scope, state })));
      }),
    ),
  );

  protected readonly personal = computed<CatalogResult<PersonalReview> | null>(() => {
    const scope = this.scope();
    if (!scope) return null;
    const cached = this.scopedState();
    return cached?.scope === scope ? cached.state : { status: 'loading' };
  });
  protected readonly mode = computed(() => {
    const mode = this.panelMode();
    return mode?.scope === this.scope() ? mode.kind : null;
  });
  protected readonly busy = computed(() => this.activeMutation()?.scope === this.scope());
  protected readonly feedback = computed(() => {
    const feedback = this.lastFeedback();
    return feedback?.scope === this.scope() ? feedback : null;
  });

  constructor() {
    this.scopeChanges
      .pipe(
        switchMap((scope) =>
          scope
            ? this.commands.pipe(
                exhaustMap((command) =>
                  command.scope === scope && this.scope() === scope ? this.execute(command) : EMPTY,
                ),
              )
            : EMPTY,
        ),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected retry(): void {
    this.refresh.next();
  }

  protected open(kind: 'edit' | 'delete'): void {
    const scope = this.scope();
    if (!scope || this.busy()) return;
    this.lastFeedback.set(null);
    this.panelMode.set({ scope, kind });
  }

  protected cancel(): void {
    this.panelMode.set(null);
    this.lastFeedback.set(null);
  }

  protected save(body: SaveProductReviewDto): void {
    const scope = this.scope();
    const state = this.personal();
    if (
      !scope ||
      this.mode() !== 'edit' ||
      state?.status !== 'loaded' ||
      (!state.value.mine && !state.value.eligibility.canReview)
    )
      return;

    this.commands.next({ scope, type: state.value.mine ? 'edit' : 'create', body });
  }

  protected deleteMine(): void {
    const scope = this.scope();
    const state = this.personal();
    if (!scope || this.mode() !== 'delete' || state?.status !== 'loaded' || !state.value.mine)
      return;

    this.commands.next({ scope, type: 'delete' });
  }

  private execute(command: Mutation): Observable<unknown> {
    if (this.auth.activeSession()?.user !== command.scope.user) return EMPTY;

    const productId = command.scope.productId;
    const request: Observable<unknown> =
      command.type === 'create'
        ? this.api.create(productId, command.body)
        : command.type === 'edit'
          ? this.api.updateMine(productId, command.body)
          : this.api.deleteMine(productId);
    this.activeMutation.set(command);
    this.lastFeedback.set(null);
    return request.pipe(
      tap(() => {
        if (this.scope() !== command.scope) return;

        this.panelMode.set(null);
        const message =
          command.type === 'create'
            ? 'Review published.'
            : command.type === 'edit'
              ? 'Review updated.'
              : 'Review deleted.';
        this.lastFeedback.set({ scope: command.scope, message });
        this.retry();
        this.reviewChanged.emit();
      }),
      catchError((error: unknown) => {
        if (this.scope() === command.scope) {
          this.lastFeedback.set({ scope: command.scope, error: normalizeHttpError(error) });
        }
        return EMPTY;
      }),
      finalize(() => {
        if (this.activeMutation() === command) this.activeMutation.set(null);
      }),
    );
  }
}
