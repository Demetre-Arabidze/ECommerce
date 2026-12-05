import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../../environments/environment';
import { routes } from '../../../app.routes';
import { SESSION_KEY } from '../../../core/auth/auth-session';
import { authFixture } from '../../../core/auth/auth.fixtures';
import { AuthService } from '../../../core/auth/auth.service';
import { jwtInterceptor } from '../../../core/auth/jwt.interceptor';
import { PagedResult } from '../../../shared/models/paged-result';
import { productFixture } from '../../catalog/product.fixtures';
import { ProductStatus } from '../../catalog/product.models';
import { ManageProductReviewDto } from '../../catalog/reviews/review.models';
import { flushShopping } from '../../shopping/shopping.fixtures';

const api = environment.apiBaseUrl;
const moderation = api + '/reviews';
const productList = api + '/products/admin';
const productDetail = productList + '/17';
const staffList = moderation + '/admin/17';
const screen = '/staff/reviews';
const selectedScreen = screen + '/17';
const missing = { status: 404, statusText: 'Not Found' };
const conflict = { status: 409, statusText: 'Conflict' };
const hiddenReview = {
  id: 72,
  productId: 17,
  userId: 25,
  rating: 2,
  title: 'Moderation fixture',
  comment: 'A review returned by the staff reviews endpoint.',
  isVerifiedPurchase: true,
  isHidden: true,
  createdAt: '2026-12-01T08:15:30',
  updatedAt: '2026-12-02T12:00:00Z',
} satisfies ManageProductReviewDto;
const visibleReview = {
  ...hiddenReview,
  id: 73,
  userId: 27,
  rating: 4,
  title: null,
  updatedAt: null,
  isHidden: false,
} satisfies ManageProductReviewDto;
const product = productFixture({
  name: 'Studio headphones',
  brand: 'Sound studio',
  categoryName: 'Audio',
  averageRating: 4.25,
  reviewCount: 2,
});

function fixturePage<T>(
  items: readonly T[],
  pageNumber: number,
  pageSize: number,
  totalCount = items.length,
): PagedResult<T> {
  const totalPages = Math.ceil(totalCount / pageSize);
  return {
    items,
    totalCount,
    totalPages,
    pageNumber,
    pageSize,
    hasPreviousPage: pageNumber > 1,
    hasNextPage: pageNumber < totalPages,
  };
}

describe('Staff review moderation', () => {
  let http: HttpTestingController;
  const dialogPrototype = HTMLDialogElement.prototype;
  const supportedShowModal = Object.getOwnPropertyDescriptor(dialogPrototype, 'showModal');
  const supportedClose = Object.getOwnPropertyDescriptor(dialogPrototype, 'close');

  beforeAll(() => {
    // jsdom supplies a dialog element without the browser's modal interactions.
    Object.defineProperties(dialogPrototype, {
      showModal: {
        configurable: true,
        value(this: HTMLDialogElement) {
          this.open = true;
        },
      },
      close: {
        configurable: true,
        value(this: HTMLDialogElement) {
          this.open = false;
        },
      },
    });
  });

  afterAll(() => {
    if (supportedShowModal) Object.defineProperty(dialogPrototype, 'showModal', supportedShowModal);
    else Reflect.deleteProperty(dialogPrototype, 'showModal');
    if (supportedClose) Object.defineProperty(dialogPrototype, 'close', supportedClose);
    else Reflect.deleteProperty(dialogPrototype, 'close');
  });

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

  async function settle(harness: RouterTestingHarness) {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function open(url = selectedScreen, roles: readonly string[] = ['StoreManager']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(url);
    await settle(harness);
    return harness;
  }

  function readList(id = 17) {
    return http.expectOne(
      (request) => request.method === 'GET' && request.url === moderation + '/admin/' + id,
    );
  }

  async function loaded(
    roles: readonly string[] = ['StoreManager'],
    url = selectedScreen,
    items: readonly ManageProductReviewDto[] = [visibleReview],
  ) {
    const harness = await open(url, roles);
    http.expectOne({ method: 'GET', url: productDetail }).flush(product);
    readList().flush(fixturePage(items, 1, 10));
    await settle(harness);
    return harness;
  }

  function content(root: ParentNode, selector?: string): string {
    const node = selector ? root.querySelector(selector) : root;
    return node?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
  }

  function button(root: ParentNode, label: string): HTMLButtonElement {
    const found = [...root.querySelectorAll('button')].find((item) => content(item) === label);
    expect(found, label).toBeDefined();
    return found!;
  }

  function link(root: ParentNode, label: string): string {
    const found = [...root.querySelectorAll('a')].find((item) => content(item) === label);
    expect(found, label).toBeDefined();
    return found!.getAttribute('href')!;
  }

  async function dialog(harness: RouterTestingHarness, label: string) {
    button(harness.routeNativeElement!, label).click();
    await settle(harness);
    const modal = harness.routeNativeElement!.querySelector<HTMLDialogElement>('dialog[open]');
    expect(modal).not.toBeNull();
    return modal!;
  }

  it.each(['Admin', 'StoreManager'])(
    'allows %s to load a direct review link and product summary',
    async (role) => {
      const harness = await open(selectedScreen, [role]);
      const shell = harness.routeNativeElement!;
      expect(content(shell)).toContain('Loading reviews…');
      http.expectNone(productList);
      const reviews = readList();
      expect(reviews.request.headers.get('Authorization')).toBe('Bearer ' + authFixture().token);
      expect(reviews.request.params.keys().sort()).toEqual(['pageNumber', 'pageSize']);
      expect(reviews.request.params.get('pageNumber')).toBe('1');
      expect(reviews.request.params.get('pageSize')).toBe('10');
      reviews.flush(fixturePage([visibleReview, hiddenReview], 1, 10, 3));
      http.expectOne(productDetail).flush({ ...product, status: ProductStatus.Inactive });
      await settle(harness);
      expect(content(shell, '#selected-product-name')).toBe(product.name);
      expect(content(shell, '.identity')).toContain('Inactive');
      expect(content(shell, '.rating')).toContain('4.25 out of 5');
      expect(content(shell, '.rating')).toContain('2 visible reviews');
      expect(content(shell)).toContain('3 stored reviews');
      expect(link(shell, 'Edit product')).toBe('/staff/products/17/edit');
      expect(shell.querySelector('[aria-label="4 out of 5 stars"]')).not.toBeNull();
      expect(content(shell, '.verified')).toBe('Verified purchase');
      expect(content(shell)).toContain('Customer #25');
      expect(shell.querySelector('time')?.getAttribute('datetime')).toBe('2026-12-01T08:15:30Z');
      expect(shell.querySelector('time[datetime="2026-12-02T12:00:00Z"]')).not.toBeNull();
      http.expectNone(api + '/products/17/reviews/summary');
    },
  );

  it('preserves the direct product link on guest sign-in without calling moderation APIs', async () => {
    const url = selectedScreen + '?isHidden=true';
    const harness = await open(url, []);
    http.expectOne(api + '/categories').flush([]);
    expect(content(harness.routeNativeElement!, 'h1')).toBe('Sign in');
    const router = TestBed.inject(Router);
    expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(url);
    http.expectNone(
      (request) => request.url.startsWith(moderation) || request.url.startsWith(productList),
    );
  });

  it('prevents Customer-only sessions from opening either review route', async () => {
    const harness = await open(screen, ['Customer']);
    http.expectOne(api + '/categories').flush([]);
    flushShopping(http);
    expect(content(harness.routeNativeElement!, 'h1')).toBe('Access denied');
    await harness.navigateByUrl(selectedScreen);
    expect(content(harness.routeNativeElement!, 'h1')).toBe('Access denied');
    http.expectNone(
      (request) => request.url.startsWith(moderation) || request.url.startsWith(productList),
    );
  });

  it('searches and pages products without loading reviews until an inactive product is selected', async () => {
    const harness = await open(screen);
    const shell = harness.routeNativeElement!;
    http.expectNone((request) => request.url.startsWith(moderation));
    http.expectOne((request) => request.url === productList).flush(fixturePage([product], 1, 5, 6));
    await settle(harness);
    const search = shell.querySelector<HTMLInputElement>('app-staff-product-picker input')!;
    search.value = 'studio';
    search.dispatchEvent(new Event('input', { bubbles: true }));
    button(shell, 'Search products').click();
    await settle(harness);
    const searchRequest = http.expectOne((request) => request.url === productList);
    expect(searchRequest.request.params.get('search')).toBe('studio');
    expect(searchRequest.request.params.get('status')).toBeNull();
    searchRequest.flush(fixturePage([product], 1, 5, 6));
    await settle(harness);
    button(shell, 'Next products').click();
    await settle(harness);
    const page = http.expectOne((request) => request.url === productList);
    expect(page.request.params.get('pageNumber')).toBe('2');
    expect(page.request.params.get('pageSize')).toBe('5');
    page.flush(fixturePage([{ ...product, status: ProductStatus.Inactive }], 2, 5, 6));
    await settle(harness);
    expect(content(shell, 'app-staff-product-picker li')).toContain('Audio · Sound studio');
    expect(shell.querySelector('app-staff-product-picker app-product-image')).not.toBeNull();
    button(shell, 'Select').click();
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe(selectedScreen);
    http.expectOne(productDetail).flush({ ...product, status: ProductStatus.Inactive });
    readList().flush(fixturePage([], 1, 10));
    await settle(harness);
    expect(content(shell)).toContain('No reviews for this product.');
  });

  it('uses server visibility filters and page numbers, cancelling obsolete pagination reads', async () => {
    const harness = await loaded();
    const shell = harness.routeNativeElement!;
    await harness.navigateByUrl(link(shell, 'Visible'));
    const visible = readList();
    expect(visible.request.params.get('isHidden')).toBe('false');
    visible.flush(fixturePage([visibleReview], 1, 10, 11));
    await settle(harness);
    expect(content(shell)).toContain('11 visible reviews');
    await harness.navigateByUrl(link(shell, 'Next'));
    const obsolete = readList();
    expect(obsolete.request.params.get('isHidden')).toBe('false');
    expect(obsolete.request.params.get('pageNumber')).toBe('2');
    await harness.navigateByUrl(link(shell, 'Hidden'));
    await settle(harness);
    expect(obsolete.cancelled).toBe(true);
    const hidden = readList();
    expect(hidden.request.params.get('isHidden')).toBe('true');
    expect(hidden.request.params.get('pageNumber')).toBe('1');
    hidden.flush(fixturePage([hiddenReview], 1, 10));
    await settle(harness);
    expect(content(shell)).toContain('1 hidden review');
    expect(content(shell, '.badge')).toBe('Hidden');
    http.expectNone(productDetail);
  });

  it('renders a long review as text without interpreting user-supplied markup', async () => {
    const comment = '<em>Markup stays visible</em>\n' + 'longword'.repeat(235);
    const harness = await loaded(['StoreManager'], selectedScreen, [{ ...visibleReview, comment }]);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.comment')?.textContent).toBe(comment);
    expect(shell.querySelector('.comment em')).toBeNull();
  });

  it('handles review errors and retries independently of the public rating', async () => {
    const harness = await open();
    const shell = harness.routeNativeElement!;
    http.expectOne(productDetail).flush({ ...product, averageRating: 0, reviewCount: 0 });
    readList().flush(
      { Message: 'Invalid review query.' },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle(harness);
    expect(content(shell)).toContain('Invalid review query.');
    expect(content(shell, '.rating')).toContain('No visible reviews');
    button(shell, 'Retry reviews').click();
    await settle(harness);
    readList().flush(fixturePage([], 1, 10));
    await settle(harness);
    expect(content(shell)).toContain('0 stored reviews');
    expect(content(shell)).toContain('No reviews for this product.');
    http.expectNone(productDetail);
  });

  it('handles invalid and missing product IDs', async () => {
    const harness = await open(screen + '/0');
    expect(content(harness.routeNativeElement!)).toContain('Invalid product ID.');
    http.expectNone(
      (request) => request.url.startsWith(moderation) || request.url.startsWith(productList),
    );
    await harness.navigateByUrl(selectedScreen);
    http.expectOne(productDetail).flush({ Message: 'Product not found.' }, missing);
    readList().flush({ Message: 'Product not found.' }, missing);
    await settle(harness);
    expect(content(harness.routeNativeElement!)).toContain('Product not found.');
    expect(harness.routeNativeElement?.querySelector('app-moderation-review')).toBeNull();
  });

  it('confirms a hide, sends exactly one visibility write and refreshes the visible rating', async () => {
    const harness = await loaded(['StoreManager'], selectedScreen + '?isHidden=false');
    const shell = harness.routeNativeElement!;
    const modal = await dialog(harness, 'Hide review');
    expect(content(modal, 'h2')).toBe('Hide review #73?');
    expect(content(modal)).toContain('can be restored');
    expect(content(modal)).toContain('rating calculations');
    http.expectNone((request) => request.method === 'PUT');
    const confirm = button(modal, 'Hide review');
    confirm.click();
    confirm.click();
    const write = http.expectOne({ method: 'PUT', url: moderation + '/73/visibility' });
    expect(write.request.body).toEqual({ isHidden: true });
    await settle(harness);
    expect(button(shell, 'Hide review').disabled).toBe(true);
    expect(content(shell)).not.toContain('Review hidden.');
    write.flush({ ...visibleReview, isHidden: true });
    await settle(harness);
    const refreshed = readList();
    expect(refreshed.request.params.get('isHidden')).toBe('false');
    refreshed.flush(fixturePage([], 1, 10));
    http.expectOne(productDetail).flush({ ...product, averageRating: 0, reviewCount: 0 });
    await settle(harness);
    expect(content(shell)).toContain('Review hidden.');
    expect(content(shell)).toContain('No visible reviews for this product.');
    expect(content(shell, '.rating')).toContain('No visible reviews');
    http.expectNone((request) => request.method === 'PUT');
  });

  it('restores a review and drops it from the filtered page after refreshing', async () => {
    const harness = await loaded(['StoreManager'], selectedScreen + '?isHidden=true', [
      hiddenReview,
    ]);
    const shell = harness.routeNativeElement!;
    const modal = await dialog(harness, 'Restore review');
    expect(content(modal)).toContain('public average');
    button(modal, 'Restore review').click();
    const write = http.expectOne({ method: 'PUT', url: moderation + '/72/visibility' });
    expect(write.request.body).toEqual({ isHidden: false });
    write.flush({ ...hiddenReview, isHidden: false });
    await settle(harness);
    const reviews = readList();
    expect(reviews.request.params.get('isHidden')).toBe('true');
    reviews.flush(fixturePage([], 1, 10));
    http.expectOne(productDetail).flush({ ...product, averageRating: 3.5, reviewCount: 3 });
    await settle(harness);
    expect(content(shell)).toContain('Review restored.');
    expect(content(shell, '.rating')).toContain('3.5 out of 5');
    expect(content(shell)).toContain('No hidden reviews for this product.');
    expect(shell.querySelector('app-moderation-review')).toBeNull();
  });

  it('keeps permanent deletion controls out of the StoreManager view', async () => {
    const harness = await loaded();
    expect(content(harness.routeNativeElement!)).not.toContain('Delete permanently');
    http.expectNone((request) => request.method === 'DELETE');
  });

  it('handles confirmed Admin deletion, HTTP 204 and an emptied last page', async () => {
    const harness = await open(selectedScreen + '?pageNumber=2', ['Admin']);
    const shell = harness.routeNativeElement!;
    http.expectOne(productDetail).flush(product);
    readList().flush(fixturePage([visibleReview], 2, 10, 11));
    await settle(harness);
    const first = await dialog(harness, 'Delete permanently');
    expect(content(first, 'h2')).toBe('Delete permanently #73?');
    expect(content(first)).toContain('cannot be reversed');
    expect(document.activeElement).toBe(button(first, 'Go back'));
    first.dispatchEvent(new Event('cancel', { cancelable: true }));
    await settle(harness);
    expect(document.activeElement).toBe(button(shell, 'Delete permanently'));
    http.expectNone((request) => request.method === 'DELETE');
    const modal = await dialog(harness, 'Delete permanently');
    button(modal, 'Delete permanently').click();
    const remove = http.expectOne({ method: 'DELETE', url: moderation + '/73' });
    expect(remove.request.body).toBeNull();
    remove.flush(null, { status: 204, statusText: 'No Content' });
    await settle(harness);
    const emptyPage = readList();
    expect(emptyPage.request.params.get('pageNumber')).toBe('2');
    emptyPage.flush(fixturePage([], 2, 10, 10));
    http.expectOne(productDetail).flush({ ...product, reviewCount: 1 });
    await settle(harness);
    const recovered = readList();
    expect(recovered.request.params.get('pageNumber')).toBe('1');
    recovered.flush(fixturePage([hiddenReview], 1, 10, 10));
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe(selectedScreen);
    expect(content(shell)).toContain('Review permanently deleted.');
    expect(content(shell)).toContain('10 stored reviews');
    expect(content(shell, '.rating')).toContain('1 visible review');
    http.expectNone(productDetail);
  });

  it.each([conflict, missing])(
    'reconciles moderation HTTP $status and requires acknowledgment',
    async (failure) => {
      const harness = await loaded();
      const shell = harness.routeNativeElement!;
      const modal = await dialog(harness, 'Hide review');
      button(modal, 'Hide review').click();
      http
        .expectOne({ method: 'PUT', url: moderation + '/73/visibility' })
        .flush({ Message: 'Review changed.' }, failure);
      await settle(harness);
      expect(content(shell)).toContain('Review changed.');
      expect(button(shell, 'Acknowledge update').disabled).toBe(true);
      readList().flush(fixturePage([hiddenReview], 1, 10));
      http.expectOne(productDetail).flush({ ...product, reviewCount: 0 });
      await settle(harness);
      expect(button(shell, 'Restore review').disabled).toBe(true);
      button(shell, 'Acknowledge update').click();
      await settle(harness);
      expect(button(shell, 'Restore review').disabled).toBe(false);
      http.expectNone((request) => request.method === 'PUT');
    },
  );

  it('reconciles ambiguous deletion without retrying it and waits for both reads before allowing actions', async () => {
    const harness = await loaded(['Admin']);
    const shell = harness.routeNativeElement!;
    const modal = await dialog(harness, 'Delete permanently');
    button(modal, 'Delete permanently').click();
    http.expectOne({ method: 'DELETE', url: moderation + '/73' }).error(new ProgressEvent('error'));
    await settle(harness);
    expect(content(shell)).toContain('The request may have succeeded.');
    readList().flush(fixturePage([], 1, 10));
    await settle(harness);
    expect(button(shell, 'Acknowledge update').disabled).toBe(true);
    http.expectOne(productDetail).flush({ ...product, averageRating: 0, reviewCount: 0 });
    await settle(harness);
    expect(button(shell, 'Acknowledge update').disabled).toBe(false);
    expect(content(shell)).not.toContain('Review permanently deleted.');
    http.expectNone((request) => request.method === 'DELETE');
  });

  it('cancels old product requests when navigating to a new product', async () => {
    const harness = await open();
    const old = readList();
    const oldProduct = http.expectOne(productDetail);
    await harness.navigateByUrl(screen + '/18');
    await settle(harness);
    expect(old.cancelled).toBe(true);
    expect(oldProduct.cancelled).toBe(true);
    readList(18).flush(fixturePage([], 1, 10));
    http
      .expectOne(productList + '/18')
      .flush({ ...product, id: 18, name: 'Another product', reviewCount: 0 });
    await settle(harness);
    expect(content(harness.routeNativeElement!, '#selected-product-name')).toBe('Another product');
  });

  it('clears moderation content and cancels an active mutation on account change', async () => {
    const harness = await loaded(['Admin']);
    const shell = harness.routeNativeElement!;
    const modal = await dialog(harness, 'Delete permanently');
    button(modal, 'Delete permanently').click();
    const write = http.expectOne({ method: 'DELETE', url: moderation + '/73' });
    TestBed.inject(AuthService)
      .login({ email: 'next@example.test', password: 'FixturePassword1' })
      .subscribe();
    http
      .expectOne(api + '/auth/login')
      .flush({ ...authFixture(['StoreManager'], 'different.fixture.session'), userId: 28 });
    await settle(harness);
    expect(write.cancelled).toBe(true);
    expect(shell.querySelector('app-moderation-review')).toBeNull();
    const reload = readList();
    expect(reload.request.headers.get('Authorization')).toBe('Bearer different.fixture.session');
    reload.flush(fixturePage([hiddenReview], 1, 10));
    http.expectOne(productDetail).flush(product);
    await settle(harness);
    expect(content(shell)).toContain('Customer #25');
    expect(content(shell)).not.toContain('Customer #27');
    expect(content(shell)).not.toContain('Delete permanently');
  });

  it.each([
    [401, 'Sign in'],
    [403, 'Access denied'],
  ] as const)(
    'uses the existing authorization behavior for HTTP %s from a refresh',
    async (status, title) => {
      const harness = await loaded();
      button(harness.routeNativeElement!, 'Refresh').click();
      await settle(harness);
      const productRequest = http.expectOne(productDetail);
      readList().flush(null, { status, statusText: title });
      await settle(harness);
      expect(productRequest.cancelled).toBe(true);
      http.expectOne(api + '/categories').flush([]);
      expect(content(harness.routeNativeElement!, 'h1')).toBe(title);
      expect(content(harness.routeNativeElement!)).not.toContain(visibleReview.comment);
    },
  );
});
