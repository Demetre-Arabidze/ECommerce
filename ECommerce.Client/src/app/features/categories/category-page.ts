import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { StorefrontCategories } from './storefront-categories';

@Component({
  selector: 'app-category-page',
  imports: [RouterLink, ContentState, PageHeading],
  template: `
    @let state = categories.state();
    @switch (state.status) {
      @case ('loading') {
        <app-page-heading title="Category" />
        <app-content-state kind="loading" title="Loading category…" />
      }
      @case ('error') {
        <app-page-heading title="Category" />
        <app-content-state
          kind="error"
          title="We couldn't load the category."
          [description]="state.error.message"
        >
          <button class="button button--secondary" type="button" (click)="categories.refresh()">
            Try again
          </button>
        </app-content-state>
      }
      @case ('loaded') {
        @if (category(); as current) {
          <app-page-heading
            [title]="current.name"
            [description]="current.description ?? undefined"
          />
          <app-content-state kind="empty" title="Product browsing is coming soon." />
        } @else {
          <app-page-heading title="Category not found" />
          <app-content-state kind="empty" title="This category is unavailable." />
        }
      }
    }
    <a routerLink="/" fragment="categories">All categories</a>
  `,
  styles: `
    :host {
      display: grid;
      justify-items: start;
      gap: var(--space-6);
    }

    app-content-state {
      width: min(100%, 44rem);
    }
  `,
})
export class CategoryPage {
  protected readonly categories = inject(StorefrontCategories);
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  protected readonly category = computed(() => {
    const state = this.categories.state();
    const id = this.params().get('id');
    return state.status === 'loaded'
      ? state.categories.find((category) => String(category.id) === id)
      : undefined;
  });
}
