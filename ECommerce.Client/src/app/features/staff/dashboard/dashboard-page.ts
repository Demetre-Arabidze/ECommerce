import { DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import {
  LucideBanknote,
  LucideClipboardList,
  LucidePackage,
  LucidePackageMinus,
  LucideRefreshCw,
  LucideTriangleAlert,
  LucideUsersRound,
} from '@lucide/angular';
import { EMPTY, Subject, catchError, exhaustMap, map, of, startWith, switchMap } from 'rxjs';
import { SessionUser } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../../core/http/api-error';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { GelPrice } from '../../catalog/components/product-price';
import { OrderStatus, orderStatusLabels } from '../../orders/order.models';
import { DashboardApi } from './dashboard-api';
import { DashboardDto } from './dashboard.models';
import { SummaryCard } from './summary-card';

interface DashboardState {
  readonly data: DashboardDto | null;
  readonly loading: boolean;
  readonly error: ApiError | null;
}

const initial: DashboardState = { data: null, loading: true, error: null };
const idle: DashboardState = { ...initial, loading: false };

const statuses = [
  { status: OrderStatus.Pending, key: 'pendingOrders', tone: 'warning' },
  { status: OrderStatus.Confirmed, key: 'confirmedOrders', tone: 'progress' },
  { status: OrderStatus.Processing, key: 'processingOrders', tone: 'progress' },
  { status: OrderStatus.Shipped, key: 'shippedOrders', tone: 'progress' },
  { status: OrderStatus.Delivered, key: 'deliveredOrders', tone: 'success' },
  { status: OrderStatus.Cancelled, key: 'cancelledOrders', tone: 'danger' },
] as const satisfies readonly { status: OrderStatus; key: keyof DashboardDto; tone: string }[];

@Component({
  selector: 'app-dashboard-page',
  imports: [
    ContentState,
    DecimalPipe,
    GelPrice,
    LucideBanknote,
    LucideClipboardList,
    LucidePackage,
    LucidePackageMinus,
    LucideRefreshCw,
    LucideTriangleAlert,
    LucideUsersRound,
    PageHeading,
    RouterLink,
    SummaryCard,
  ],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly auth = inject(AuthService);
  private readonly api = inject(DashboardApi);
  protected readonly owner = computed(() => (this.auth.hasStaffAccess() ? this.auth.user() : null));
  private readonly refreshes = new Subject<void>();
  private readonly results = toSignal(
    toObservable(this.owner).pipe(
      switchMap((owner) => {
        if (!owner) return of(null);
        let previous: DashboardDto | null = null;
        const publish = (state: DashboardState): { owner: SessionUser; state: DashboardState } => ({
          owner,
          state,
        });
        return this.refreshes.pipe(
          startWith(undefined),
          exhaustMap(() => {
            if (this.auth.activeSession()?.user !== owner) return EMPTY;
            return this.api.getSummary().pipe(
              map((data) => {
                previous = data;
                return publish({ data, loading: false, error: null });
              }),
              catchError((failure: unknown) => {
                const error = normalizeHttpError(failure);
                if (error.status === 401 || error.status === 403) previous = null;
                return of(publish({ data: previous, loading: false, error }));
              }),
              startWith(publish({ data: previous, loading: true, error: null })),
            );
          }),
        );
      }),
    ),
  );
  protected readonly state = computed(() => {
    const owner = this.owner();
    const result = this.results();
    if (!owner) return idle;
    return result?.owner === owner ? result.state : initial;
  });
  protected readonly breakdown = computed(() => {
    const data = this.state().data;
    if (!data) return [];
    return statuses.map(({ status, key, tone }) => ({
      status,
      label: orderStatusLabels[status],
      count: data[key],
      tone,
      width: data.totalOrders > 0 ? Math.min(100, (data[key] / data.totalOrders) * 100) : 0,
    }));
  });

  protected refresh(): void {
    if (this.owner() && !this.state().loading) this.refreshes.next();
  }
}
