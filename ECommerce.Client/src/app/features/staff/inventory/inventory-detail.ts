import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, linkedSignal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideRefreshCw } from '@lucide/angular';
import { Observable, catchError, filter, map, of, switchMap } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { normalizeHttpError } from '../../../core/http/api-error';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { positiveInt } from '../../catalog/catalog-query';
import { ProductImage } from '../../catalog/components/product-image';
import { ProductStatus } from '../../catalog/product.models';
import { StaffProductsApi } from '../products/staff-products-api';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { InventoryApi } from './inventory-api';
import { StockMovementDto, StockOperation } from './inventory.models';
import { StockMovementHistory } from './stock-movement-history';
import { StockOperationForm } from './stock-operation-form';
import { StockStatus } from './stock-status';

type SubmissionResult =
  | { readonly kind: 'saved'; readonly movement: StockMovementDto }
  | { readonly kind: 'changed' }
  | { readonly kind: 'unavailable'; readonly message: string };

@Component({
  selector: 'app-inventory-detail',
  imports: [
    ContentState,
    DecimalPipe,
    LucideRefreshCw,
    PageHeading,
    ProductImage,
    RouterLink,
    StaffFeedback,
    StockMovementHistory,
    StockOperationForm,
    StockStatus,
  ],
  templateUrl: './inventory-detail.html',
  styleUrl: './inventory-detail.scss',
})
export class InventoryDetail {
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthService);
  private readonly api = inject(InventoryApi);
  private readonly productsApi = inject(StaffProductsApi);
  private readonly user = staffUser();
  protected readonly productStatus = ProductStatus;
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  protected readonly productId = computed(
    () => positiveInt(this.params().get('productId')) ?? null,
  );
  private readonly scope = computed(() => {
    const id = this.productId();
    const owner = this.user();
    return id !== null && owner ? { id, owner } : null;
  });

  protected readonly product = staffResource(this.productId, (id) => this.productsApi.get(id));
  protected readonly stock = staffResource(this.productId, (id) => this.api.getStock(id));
  protected readonly history = staffResource(this.productId, (id) => this.api.getMovements(id));
  protected readonly write = staffWrite(this.scope);
  protected readonly saved = linkedSignal({
    source: this.scope,
    computation: (): number | null => null,
  });
  protected readonly review = linkedSignal({
    source: this.scope,
    computation: (): string | null => null,
  });
  protected readonly refreshed = computed(
    () => this.stock.state().status === 'loaded' && this.history.state().status === 'loaded',
  );

  protected refresh(): void {
    if (this.write.busy()) return;
    this.refreshInventory();
  }

  protected acknowledge(): void {
    if (this.write.busy() || !this.refreshed()) return;
    this.review.set(null);
    this.write.reset();
  }

  protected submit(operation: StockOperation): void {
    const scope = this.scope();
    const stock = this.stock.state();
    if (
      !scope ||
      this.write.blocked() ||
      this.review() ||
      this.product.state().status !== 'loaded' ||
      stock.status !== 'loaded'
    )
      return;
    this.saved.set(null);
    const request = this.api.getStock(scope.id).pipe(
      map((value) => ({ kind: 'checked', stock: value.stock }) as const),
      catchError((failure: unknown) =>
        of({ kind: 'unavailable', message: normalizeHttpError(failure).message } as const),
      ),
      filter(() => this.scope() === scope && this.auth.activeSession()?.user === scope.owner),
      switchMap((latest): Observable<SubmissionResult> => {
        if (latest.kind === 'unavailable') return of(latest);
        if (latest.stock !== stock.value.stock) return of({ kind: 'changed' });
        return this.mutate(scope.id, operation).pipe(
          map((movement) => ({ kind: 'saved', movement })),
        );
      }),
    );
    this.write.run(
      request,
      null,
      (result) => {
        switch (result.kind) {
          case 'saved':
            this.saved.set(result.movement.newStock);
            break;
          case 'changed':
            this.review.set(
              'Stock changed since this operation was opened. Review the latest inventory before starting again.',
            );
            break;
          case 'unavailable':
            this.review.set('The stock check failed before submission. ' + result.message);
            break;
        }
        this.refreshInventory();
      },
      ({ error, uncertain }) => {
        if (uncertain || error.status === 409 || error.status === 400) {
          this.review.set(
            uncertain
              ? 'Check the latest stock and movement history for this operation before starting another.'
              : 'The server rejected the operation. Review the latest stock and movement history before starting again.',
          );
          this.refreshInventory();
        }
      },
    );
  }

  private refreshInventory(): void {
    this.stock.refresh();
    this.history.refresh();
  }

  private mutate(id: number, operation: StockOperation): Observable<StockMovementDto> {
    switch (operation.kind) {
      case 'in':
        return this.api.stockIn(id, operation.request);
      case 'out':
        return this.api.stockOut(id, operation.request);
      case 'adjust':
        return this.api.adjust(id, operation.request);
    }
  }
}
