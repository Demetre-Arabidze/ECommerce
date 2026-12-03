import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../../environments/environment';
import { routes } from '../../../app.routes';
import { authFixture } from '../../../core/auth/auth.fixtures';
import { SESSION_KEY } from '../../../core/auth/auth-session';
import { AuthService } from '../../../core/auth/auth.service';
import { jwtInterceptor } from '../../../core/auth/jwt.interceptor';
import { PagedResult } from '../../../shared/models/paged-result';
import { flushShopping } from '../../shopping/shopping.fixtures';
import { productFixture } from '../product.fixtures';
import { ProductDto, ProductStatus } from '../product.models';
import {
  ManageProductReviewDto,
  ProductRatingSummaryDto,
  ProductReviewDto,
} from '../reviews/review.models';

const api = environment.apiBaseUrl;
const productUrl = api + '/products/17';
const reviewsUrl = productUrl + '/reviews';
const noRatings: ProductRatingSummaryDto = {
  averageRating: 0,
  totalReviews: 0,
  fiveStarCount: 0,
  fourStarCount: 0,
  threeStarCount: 0,
  twoStarCount: 0,
  oneStarCount: 0,
};

function publicReview(overrides: Partial<ProductReviewDto> = {}): ProductReviewDto {
  return {
    id: 42,
    productId: 17,
    rating: 5,
    title: 'Useful purchase',
    comment: 'It arrived in good condition.',
    isVerifiedPurchase: true,
    createdAt: '2026-11-22T12:00:00Z',
    updatedAt: null,
    ...overrides,
  };
}

function reviewPage(
  items: readonly ProductReviewDto[] = [],
  number = 1,
  count = items.length,
): PagedResult<ProductReviewDto> {
  const totalPages = Math.ceil(count / 10);
  return {
    items,
    pageNumber: number,
    pageSize: 10,
    totalCount: count,
    totalPages,
    hasPreviousPage: number > 1,
    hasNextPage: number < totalPages,
  };
}

describe('Product details and review integration', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.removeItem(SESSION_KEY);
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes, withComponentInputBinding()),
        provideHttpClient(withInterceptors([jwtInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    try {
      http.verify();
    } finally {
      TestBed.resetTestingModule();
      sessionStorage.removeItem(SESSION_KEY);
    }
  });

  async function settle(harness: RouterTestingHarness): Promise<void> {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function open(
    path = '/products/17',
    roles?: readonly string[],
  ): Promise<RouterTestingHarness> {
    if (roles) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    http.expectOne(api + '/categories').flush([]);
    await settle(harness);
    if (roles?.includes('Customer')) flushShopping(http);
    return harness;
  }

  async function loadProduct(
    harness: RouterTestingHarness,
    product: ProductDto = productFixture(),
  ): Promise<void> {
    http.expectOne(api + '/products/' + product.id).flush(product);
    await settle(harness);
  }

  function listing(page = 1, url = reviewsUrl) {
    return http.expectOne(
      (request) =>
        request.method === 'GET' &&
        request.url === url &&
        request.params.get('pageNumber') === String(page) &&
        request.params.get('pageSize') === '10',
    );
  }

  function flushPublic(summary = noRatings, page = reviewPage(), base = productUrl): void {
    listing(1, base + '/reviews').flush(page);
    http.expectOne(base + '/reviews/summary').flush(summary);
  }

  function flushMedia(base = productUrl): void {
    http.expectOne(base + '/images').flush([]);
    http.expectOne(base + '/specifications').flush([]);
  }

  function flushPersonal(canReview: boolean, mine: ManageProductReviewDto | null = null): void {
    http.expectOne(reviewsUrl + '/can-review').flush({ canReview });
    const own = http.expectOne({ method: 'GET', url: reviewsUrl + '/my' });
    if (mine) own.flush(mine);
    else own.flush(null, { status: 204, statusText: 'No Content' });
  }

  function click(shell: HTMLElement, selector: string, label: string): void {
    const button = [...shell.querySelectorAll<HTMLButtonElement>(selector)].find(
      (item) => item.textContent?.trim() === label,
    );
    expect(button, label).toBeDefined();
    button!.click();
  }

  function setValue(shell: HTMLElement, selector: string, value: string): void {
    const field = shell.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function submit(shell: HTMLElement): void {
    shell
      .querySelector('app-review-editor form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  it('loads the detail, image gallery and specifications and preserves backend image order', async () => {
    const harness = await open();
    expect(harness.routeNativeElement?.textContent).toContain('Loading product');
    await loadProduct(
      harness,
      productFixture({ primaryImageUrl: 'https://images.example.test/main.jpg' }),
    );
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.image-stage img')?.getAttribute('src')).toContain('main.jpg');
    expect(shell.textContent).toContain('Loading product images');

    http.expectOne(productUrl + '/images').flush([
      {
        id: 2,
        productId: 17,
        imageUrl: 'https://images.example.test/main.jpg',
        isPrimary: true,
        displayOrder: 2,
      },
      {
        id: 3,
        productId: 17,
        imageUrl: 'https://images.example.test/side.jpg',
        isPrimary: false,
        displayOrder: 0,
      },
    ]);
    http
      .expectOne(productUrl + '/specifications')
      .flush([{ id: 6, productId: 17, name: 'Connection', value: 'Bluetooth 5.3' }]);
    flushPublic();
    await settle(harness);

    const thumbnails = shell.querySelectorAll<HTMLButtonElement>('.thumbnails button');
    expect(thumbnails[0].getAttribute('aria-pressed')).toBe('true');
    expect(thumbnails[0].getAttribute('aria-label')).toContain('primary');
    thumbnails[1].click();
    harness.detectChanges();
    expect(shell.querySelector('.image-stage img')?.getAttribute('src')).toContain('side.jpg');

    shell.querySelector('.image-stage img')!.dispatchEvent(new Event('error'));
    harness.detectChanges();
    expect(shell.querySelector('.image-stage')?.textContent).toContain('Image unavailable');
    thumbnails[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true }));
    harness.detectChanges();
    expect(shell.querySelector('.image-stage img')?.getAttribute('src')).toContain('main.jpg');
    thumbnails[1].click();
    harness.detectChanges();
    expect(shell.querySelector('.image-stage img')).toBeNull();
    expect(shell.querySelector('.specifications dt')?.textContent).toBe('Connection');
    expect(shell.querySelector('.specifications dd')?.textContent).toBe('Bluetooth 5.3');
    expect(shell.querySelector('nav.breadcrumbs a[href="/products?categoryId=1"]')).not.toBeNull();
    http.expectNone(productUrl + '/images');
  });

  it.each(['/products/0', '/products/no-id', '/products/2147483648'])(
    'shows unavailable without a product request for invalid ID %s',
    async (path) => {
      const harness = await open(path);
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe(
        'Product unavailable',
      );
      http.expectNone((request) => request.url.startsWith(api + '/products'));
    },
  );

  it('handles an unavailable or inactive product without fetching related resources', async () => {
    const harness = await open();
    http
      .expectOne(productUrl)
      .flush({ Message: 'Product not found.' }, { status: 404, statusText: 'Not Found' });
    await settle(harness);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe(
      'Product unavailable',
    );
    await harness.navigateByUrl('/products/18');
    await loadProduct(harness, productFixture({ id: 18, status: ProductStatus.Inactive }));
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe(
      'Product unavailable',
    );
    http.expectNone((request) => request.url.startsWith(api + '/products'));
  });

  it('renders real savings, original and final prices, and honest empty states', async () => {
    const harness = await open();
    await loadProduct(
      harness,
      productFixture({
        description: null,
        stock: 3,
        pricing: {
          originalPrice: 199.9,
          finalPrice: 149.9,
          discountAmount: 50,
          discountId: 2,
          discountName: 'Test offer',
          hasDiscount: true,
        },
      }),
    );
    flushMedia();
    flushPublic();
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.pricing strong')?.textContent).toContain('149.90\u00a0₾');
    expect(shell.querySelector('.pricing s')?.textContent).toContain('199.90\u00a0₾');
    expect(shell.querySelector('.saving')?.textContent).toContain('Save 50.00\u00a0₾');
    expect(shell.querySelector('.saving')?.textContent).toContain('Test offer');
    expect(shell.querySelector('.availability')?.textContent).toContain('In stock');
    expect(shell.querySelector('.image-stage')?.textContent).toContain('Image unavailable');
    expect(shell.querySelector('#product-description')?.textContent).toContain(
      'No product description',
    );
    expect(shell.querySelector('#product-specifications')?.textContent).toContain(
      'No specifications',
    );
    expect(shell.querySelector('#product-reviews')?.textContent).toContain(
      'There are no published reviews',
    );
    expect(shell.querySelector('.review-jump')?.textContent).toContain('No reviews yet');
  });

  it('uses the actual rating distribution and paginates public reviews without reloading the summary', async () => {
    const harness = await open();
    await loadProduct(harness);
    flushMedia();
    flushPublic(
      {
        ...noRatings,
        totalReviews: 12,
        averageRating: 4.5,
        fiveStarCount: 7,
        fourStarCount: 4,
        threeStarCount: 1,
      },
      reviewPage([publicReview({ rating: 4 })], 1, 12),
    );
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect([...shell.querySelectorAll('.count')].map((count) => count.textContent?.trim())).toEqual(
      ['7', '4', '1', '0', '0'],
    );
    expect(shell.querySelector('.review-jump')?.textContent).toContain('4.5 out of 5');
    const rating = shell.querySelector('app-review-stars [role="img"]');
    expect(rating?.getAttribute('aria-label')).toBe('4 out of 5 stars');
    expect(
      [...(rating?.querySelectorAll('svg') ?? [])].map((star) => star.style.fill.toLowerCase()),
    ).toEqual(['currentcolor', 'currentcolor', 'currentcolor', 'currentcolor', '']);
    expect(shell.querySelector('.verified')?.textContent).toContain('Verified purchase');
    expect(shell.querySelector('time')?.getAttribute('datetime')).toBe('2026-11-22T12:00:00Z');
    expect(shell.querySelector('.review-pagination')?.textContent).toContain('Page 1 of 2');

    click(shell, '.review-pagination button', 'Next');
    listing(2).flush(
      reviewPage([publicReview({ id: 43, title: null, isVerifiedPurchase: false })], 2, 12),
    );
    await settle(harness);
    expect(shell.querySelector('.review-pagination')?.textContent).toContain('Page 2 of 2');
    expect(shell.querySelector('.verified')).toBeNull();
    http.expectNone(reviewsUrl + '/summary');
  });

  it('keeps product information visible when reviews fail and retries only the failed list', async () => {
    const harness = await open();
    await loadProduct(harness);
    flushMedia();
    http.expectOne(reviewsUrl + '/summary').flush(noRatings);
    listing().flush({ Message: 'Reviews were unavailable.' }, { status: 500, statusText: 'Error' });
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('h1')?.textContent).toBe('Catalog test product');
    expect(shell.querySelector('.review-column [role=alert]')?.textContent).toContain(
      'Reviews were unavailable.',
    );
    click(shell, '.review-column button', 'Try again');
    listing().flush(reviewPage());
    await settle(harness);
    expect(shell.querySelector('.review-column')?.textContent).toContain(
      'There are no published reviews',
    );
    http.expectNone(reviewsUrl + '/summary');
  });

  it.each([{ roles: undefined }, { roles: ['StoreManager'] }, { roles: ['Admin'] }])(
    'keeps customer-only review endpoints away from a guest or staff-only account',
    async ({ roles }) => {
      const harness = await open('/products/17', roles);
      await loadProduct(harness);
      flushMedia();
      flushPublic();
      await settle(harness);
      const shell = harness.routeNativeElement!;
      http.expectNone(reviewsUrl + '/my');
      http.expectNone(reviewsUrl + '/can-review');
      if (!roles) {
        expect(shell.querySelector('.personal-review a')?.getAttribute('href')).toBe(
          '/login?returnUrl=%2Fproducts%2F17%23product-reviews',
        );
      } else {
        expect(shell.querySelector('.personal-review')?.textContent).toContain('customer accounts');
        expect(shell.querySelector('.personal-review a')).toBeNull();
      }
    },
  );

  it('handles a 204 personal review and withholds creation when the backend says ineligible', async () => {
    const harness = await open('/products/17', ['Customer']);
    await loadProduct(harness);
    flushMedia();
    flushPublic();
    flushPersonal(false);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.personal-review')?.textContent).toContain(
      'order containing it is delivered',
    );
    expect(shell.querySelector('.personal-review button')).toBeNull();
  });

  it('validates the review form, prevents duplicate creation and refreshes public and personal state', async () => {
    const harness = await open('/products/17', ['Customer']);
    await loadProduct(harness);
    flushMedia();
    flushPublic();
    flushPersonal(true);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    click(shell, '.personal-review button', 'Write a review');
    await settle(harness);

    setValue(shell, '#edit-review-comment', '   ');
    submit(shell);
    await settle(harness);
    expect(shell.querySelector('#edit-rating-error')?.textContent).toContain('1 to 5');
    expect(shell.querySelector('#edit-comment-error')?.textContent).toContain(
      'Enter a review comment',
    );
    shell.querySelectorAll<HTMLInputElement>('input[type=radio]')[4].click();
    setValue(shell, '#edit-review-title', 'x'.repeat(151));
    setValue(shell, '#edit-review-comment', 'x'.repeat(2001));
    submit(shell);
    await settle(harness);
    expect(shell.querySelector('#edit-title-error')?.textContent).toContain('150');
    expect(shell.querySelector('#edit-comment-error')?.textContent).toContain('2,000');
    http.expectNone({ method: 'POST', url: reviewsUrl });

    setValue(shell, '#edit-review-title', '');
    setValue(shell, '#edit-review-comment', '  Great quality.  ');
    submit(shell);
    submit(shell);
    const create = http.expectOne({ method: 'POST', url: reviewsUrl });
    expect(create.request.body).toEqual({ rating: 5, title: null, comment: 'Great quality.' });
    const saved: ManageProductReviewDto = {
      ...publicReview({ title: null, comment: 'Great quality.' }),
      userId: 4,
      isHidden: false,
    };
    create.flush(saved, { status: 201, statusText: 'Created' });

    flushPublic(
      { ...noRatings, averageRating: 5, totalReviews: 1, fiveStarCount: 1 },
      reviewPage([publicReview({ title: null, comment: saved.comment })]),
    );
    flushPersonal(false, saved);
    await settle(harness);
    expect(shell.querySelector('.personal-review')?.textContent).toContain('Review published.');
    expect(shell.querySelector('.review-jump')?.textContent).toContain('5.0 out of 5');
    expect(shell.querySelector('.review-list')?.textContent).toContain('Great quality.');
    http.expectNone(productUrl);
  });

  it('allows editing and confirmed deletion of a hidden review while it stays out of the public list', async () => {
    const harness = await open('/products/17', ['Customer', 'StoreManager']);
    await loadProduct(harness);
    flushMedia();
    flushPublic();
    const hidden: ManageProductReviewDto = {
      ...publicReview({ comment: 'Hidden customer review.' }),
      userId: 4,
      isHidden: true,
    };
    flushPersonal(false, hidden);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.personal-review')?.textContent).toContain('hidden from public');
    expect(shell.querySelector('.review-list')).toBeNull();
    expect(shell.querySelector('.review-jump')?.textContent).toContain('No reviews yet');

    click(shell, '.personal-review button', 'Edit review');
    await settle(harness);
    setValue(shell, '#edit-review-comment', 'Updated while hidden.');
    submit(shell);
    const edit = http.expectOne({ method: 'PUT', url: reviewsUrl + '/my' });
    expect(edit.request.body).toEqual({
      rating: 5,
      title: hidden.title,
      comment: 'Updated while hidden.',
    });
    const updated = { ...hidden, comment: 'Updated while hidden.' };
    edit.flush(updated);
    flushPublic();
    flushPersonal(false, updated);
    await settle(harness);
    expect(shell.querySelector('.personal-review')?.textContent).toContain('Updated while hidden.');
    expect(shell.querySelector('.review-list')).toBeNull();

    click(shell, '.personal-review button', 'Delete review');
    await settle(harness);
    http.expectNone({ method: 'DELETE', url: reviewsUrl + '/my' });
    click(shell, '.personal-review button', 'Cancel');
    await settle(harness);
    expect(shell.querySelector('#delete-review-confirmation')).toBeNull();
    click(shell, '.personal-review button', 'Delete review');
    await settle(harness);
    click(shell, '#delete-review-confirmation button', 'Confirm deletion');
    http
      .expectOne({ method: 'DELETE', url: reviewsUrl + '/my' })
      .flush(null, { status: 204, statusText: 'No Content' });
    flushPublic();
    flushPersonal(true);
    await settle(harness);
    expect(shell.querySelector('.personal-review')?.textContent).toContain('Review deleted.');
  });

  it('cancels previous media and review requests on product navigation', async () => {
    const harness = await open('/products/17', ['Customer']);
    await loadProduct(harness);
    const stale = [
      http.expectOne(productUrl + '/images'),
      http.expectOne(productUrl + '/specifications'),
      listing(),
      http.expectOne(reviewsUrl + '/summary'),
      http.expectOne(reviewsUrl + '/my'),
      http.expectOne(reviewsUrl + '/can-review'),
    ];
    await harness.navigateByUrl('/products/18');
    await loadProduct(harness, productFixture({ id: 18, name: 'Another product' }));
    const next = api + '/products/18';
    flushMedia(next);
    flushPublic(noRatings, reviewPage(), next);
    http.expectOne(next + '/reviews/can-review').flush({ canReview: false });
    http.expectOne(next + '/reviews/my').flush(null, { status: 204, statusText: 'No Content' });
    await settle(harness);
    expect(stale.every((request) => request.cancelled)).toBe(true);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Another product');
  });

  it('cancels review mutation on session change and keeps the next customer state separate', async () => {
    const harness = await open('/products/17', ['Customer']);
    await loadProduct(harness);
    flushMedia();
    flushPublic();
    flushPersonal(true);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    click(shell, '.personal-review button', 'Write a review');
    await settle(harness);
    shell.querySelectorAll<HTMLInputElement>('input[type=radio]')[3].click();
    setValue(shell, '#edit-review-comment', 'Previous session.');
    submit(shell);
    const stale = http.expectOne({ method: 'POST', url: reviewsUrl });

    TestBed.inject(AuthService)
      .login({ email: 'second@example.test', password: 'FixturePassword1' })
      .subscribe();
    http
      .expectOne(api + '/auth/login')
      .flush({ ...authFixture(['Customer']), userId: 5, email: 'second@example.test' });
    await settle(harness);
    flushShopping(http);
    flushPersonal(false);
    await settle(harness);

    expect(stale.cancelled).toBe(true);
    expect(shell.querySelector('.personal-review')?.textContent).toContain(
      'order containing it is delivered',
    );
    expect(shell.querySelector('.personal-review')?.textContent).not.toContain('Previous session.');
    http.expectNone(reviewsUrl + '/summary');
  });
});
