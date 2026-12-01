import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideSearch, LucideSlidersHorizontal } from '@lucide/angular';
import {
  Subject,
  combineLatest,
  debounceTime,
  distinctUntilChanged,
  filter,
  map,
  merge,
  startWith,
  switchMap,
} from 'rxjs';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { StorefrontCategories } from '../../categories/storefront-categories';
import {
  DEFAULT_CATALOG_QUERY,
  catalogParams,
  isCatalogPrice,
  readCatalogQuery,
  sameCatalogQuery,
} from '../catalog-query';
import { catalogResult } from '../catalog-result';
import { ProductCard } from '../components/product-card';
import { ProductQuery, ProductSort } from '../product.models';
import { ProductsApi } from '../products-api';

function priceRange(control: AbstractControl): ValidationErrors | null {
  const minimum = control.get('minPrice')?.value as number | null;
  const maximum = control.get('maxPrice')?.value as number | null;
  if (
    (minimum !== null && !isCatalogPrice(minimum)) ||
    (maximum !== null && !isCatalogPrice(maximum))
  ) {
    return { invalidPrice: true };
  }
  return minimum !== null && maximum !== null && minimum > maximum
    ? { reversedPrices: true }
    : null;
}

@Component({
  selector: 'app-catalog-page',
  imports: [
    ContentState,
    LucideSearch,
    LucideSlidersHorizontal,
    PageHeading,
    ProductCard,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './catalog-page.html',
  styleUrls: ['./catalog-page.scss', '../components/product-grid.scss'],
})
export class CatalogPage {
  private readonly api = inject(ProductsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly routeQuery = inject(ActivatedRoute).queryParamMap.pipe(map(readCatalogQuery));
  private readonly refreshRequests = new Subject<void>();
  protected readonly categories = inject(StorefrontCategories);
  protected readonly filtersOpen = signal(false);
  protected readonly query = toSignal(this.routeQuery, { requireSync: true });
  protected readonly unlistedCategoryId = computed(() => {
    const id = this.query().categoryId;
    const state = this.categories.state();
    return id !== undefined &&
      (state.status !== 'loaded' || !state.categories.some((category) => category.id === id))
      ? id
      : undefined;
  });
  protected readonly search = new FormControl('', {
    nonNullable: true,
    validators: Validators.maxLength(200),
  });
  protected readonly sort = new FormControl<ProductSort>('newest', { nonNullable: true });
  protected readonly filters = new FormGroup(
    {
      categoryId: new FormControl<number | null>(null),
      brand: new FormControl('', { nonNullable: true, validators: Validators.maxLength(100) }),
      minPrice: new FormControl<number | null>(null),
      maxPrice: new FormControl<number | null>(null),
      inStock: new FormControl<boolean | null>(null),
    },
    { validators: priceRange },
  );

  protected readonly result = toSignal(
    combineLatest([
      this.routeQuery.pipe(distinctUntilChanged(sameCatalogQuery)),
      this.refreshRequests.pipe(startWith(undefined)),
    ]).pipe(switchMap(([query]) => catalogResult(this.api.list(query)))),
    { requireSync: true },
  );

  constructor() {
    this.routeQuery
      .pipe(
        switchMap((query) => {
          this.syncControls(query);

          return merge(
            this.search.valueChanges.pipe(
              debounceTime(300),
              filter((value) => value === this.search.value && this.search.valid),
              map((search): Partial<ProductQuery> => ({ search: search.trim() || undefined })),
            ),
            this.sort.valueChanges.pipe(
              map((sortBy): Partial<ProductQuery> => ({ sortBy, search: this.currentSearch() })),
            ),
          );
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((changes) => this.applyChanges(changes));
  }

  protected applySearch(): void {
    if (this.search.valid) this.applyChanges({ search: this.currentSearch() });
  }

  protected applyFilters(): void {
    this.filters.markAllAsTouched();
    if (this.filters.invalid) return;

    const values = this.filters.getRawValue();
    this.applyChanges({
      search: this.currentSearch(),
      categoryId: values.categoryId ?? undefined,
      brand: values.brand.trim() || undefined,
      minPrice: values.minPrice ?? undefined,
      maxPrice: values.maxPrice ?? undefined,
      inStock: values.inStock ?? undefined,
    });
  }

  protected clearFilters(): void {
    this.syncControls(DEFAULT_CATALOG_QUERY);
    this.navigate(DEFAULT_CATALOG_QUERY);
  }

  protected goToPage(pageNumber: number): void {
    const result = this.result();
    if (
      result.status === 'loaded' &&
      Number.isInteger(pageNumber) &&
      pageNumber >= 1 &&
      pageNumber <= result.value.totalPages
    ) {
      this.navigate({ ...this.query(), pageNumber });
    }
  }

  protected retry(): void {
    this.refreshRequests.next();
  }

  private syncControls(query: ProductQuery): void {
    this.search.setValue(query.search ?? '', { emitEvent: false });
    this.sort.setValue(query.sortBy, { emitEvent: false });
    this.filters.reset(
      {
        categoryId: query.categoryId ?? null,
        brand: query.brand ?? '',
        minPrice: query.minPrice ?? null,
        maxPrice: query.maxPrice ?? null,
        inStock: query.inStock ?? null,
      },
      { emitEvent: false },
    );
  }

  private currentSearch(): string | undefined {
    return this.search.valid ? this.search.value.trim() || undefined : this.query().search;
  }

  private applyChanges(changes: Partial<ProductQuery>): void {
    const query = this.query();
    const next = { ...query, ...changes };
    if (!sameCatalogQuery(query, next)) {
      this.navigate({ ...next, pageNumber: 1 });
    }
  }

  private navigate(query: ProductQuery): void {
    void this.router.navigate(['/products'], { queryParams: catalogParams(query) });
  }
}
