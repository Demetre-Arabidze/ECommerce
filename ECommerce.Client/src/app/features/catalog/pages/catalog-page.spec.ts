import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NavigationEnd, Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { filter, firstValueFrom } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { routes } from '../../../app.routes';
import { productFixture, productPage } from '../product.fixtures';

const api = environment.apiBaseUrl + '/products';

describe('Catalog routes and API requests', () => {
  let http: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes, withComponentInputBinding()),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => {
    try {
      http.verify();
    } finally {
      TestBed.resetTestingModule();
    }
  });

  async function open(url: string): Promise<RouterTestingHarness> {
    const harness = await RouterTestingHarness.create(url);
    http
      .expectOne(environment.apiBaseUrl + '/categories')
      .flush([{ id: 1, name: 'Electronics', description: null, imageUrl: null, parentId: null }]);
    harness.detectChanges();
    return harness;
  }

  function nextNavigation(): Promise<NavigationEnd> {
    return firstValueFrom(
      router.events.pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd)),
    );
  }

  function setInput(shell: HTMLElement, id: string, value: string): void {
    const field = shell.querySelector<HTMLInputElement>('#' + id)!;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function submit(shell: HTMLElement, selector: string): void {
    shell
      .querySelector(selector)
      ?.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  it('loads the requested server page, displays its total and restores filters from the URL', async () => {
    const harness = await open(
      '/products?search=phone&brand=Demo&categoryId=1&minPrice=0&maxPrice=750&inStock=false&sortBy=pricedesc&pageNumber=2&pageSize=24',
    );
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.results [role=status]')?.textContent).toContain(
      'Loading products',
    );
    const request = http.expectOne((candidate) => candidate.url === api);
    const params = request.request.params;
    expect(Object.fromEntries(params.keys().map((key) => [key, params.get(key)]))).toEqual({
      search: 'phone',
      brand: 'Demo',
      categoryId: '1',
      minPrice: '0',
      maxPrice: '750',
      inStock: 'false',
      sortBy: 'pricedesc',
      pageNumber: '2',
      pageSize: '24',
    });
    request.flush(productPage([productFixture()], 2, 24, 35));
    harness.detectChanges();

    expect(shell.querySelector<HTMLInputElement>('#catalog-search')?.value).toBe('phone');
    expect(shell.querySelector<HTMLInputElement>('#filter-brand')?.value).toBe('Demo');
    expect(
      shell.querySelector<HTMLSelectElement>('#filter-category')?.selectedOptions[0].textContent,
    ).toBe('Electronics');
    expect(shell.querySelector('.result-count')?.textContent).toContain('35 products');
    expect(shell.querySelector('.pagination')?.textContent).toContain('Page 2 of 2');
    expect(shell.querySelector('app-product-card a')?.getAttribute('href')).toBe('/products/17');
    http.expectNone((candidate) => candidate.url.includes('/images'));
  });

  it('debounces search, uses the final text, resets the page and cancels the stale HTTP request', async () => {
    const harness = await open('/products?pageNumber=3');
    const stale = http.expectOne((candidate) => candidate.url === api);
    const shell = harness.routeNativeElement!;
    const navigation = nextNavigation();
    setInput(shell, 'catalog-search', 'p');
    setInput(shell, 'catalog-search', 'phones');
    http.expectNone((candidate) => candidate.url === api);

    await navigation;
    const next = http.expectOne((candidate) => candidate.url === api);
    expect(next.request.params.get('search')).toBe('phones');
    expect(next.request.params.get('pageNumber')).toBe('1');
    expect(stale.cancelled).toBe(true);
    expect(router.url).toBe('/products?search=phones');
    next.flush(productPage());
  });

  it('resets pagination on filter changes and uses the returned pagination for next and previous', async () => {
    const harness = await open('/products?pageNumber=2');
    http
      .expectOne((candidate) => candidate.url === api)
      .flush(productPage([productFixture()], 2, 12, 29));
    harness.detectChanges();
    const shell = harness.routeNativeElement!;

    const pageNavigation = nextNavigation();
    (shell.querySelectorAll('.pagination button')[1] as HTMLButtonElement).click();
    await pageNavigation;
    http
      .expectOne((candidate) => candidate.url === api && candidate.params.get('pageNumber') === '3')
      .flush(productPage([productFixture()], 3, 12, 29));
    harness.detectChanges();

    const filterNavigation = nextNavigation();
    setInput(shell, 'filter-brand', 'Demo');
    submit(shell, '#catalog-filters');
    await filterNavigation;
    http
      .expectOne(
        (candidate) =>
          candidate.url === api &&
          candidate.params.get('pageNumber') === '1' &&
          candidate.params.get('brand') === 'Demo',
      )
      .flush(productPage());
    expect(router.url).toBe('/products?brand=Demo');

    await harness.navigateByUrl('/products?pageNumber=3');
    http
      .expectOne((candidate) => candidate.url === api && candidate.params.get('pageNumber') === '3')
      .flush(productPage([productFixture()], 3, 12, 29));
    harness.detectChanges();
    expect(shell.querySelector<HTMLInputElement>('#filter-brand')?.value).toBe('');
    expect(shell.querySelector('.pagination')?.textContent).toContain('Page 3 of 3');
  });

  it('shows a price error, clears a draft on the default URL, and does not send invalid prices', async () => {
    const harness = await open('/products');
    http.expectOne((candidate) => candidate.url === api).flush(productPage());
    const shell = harness.routeNativeElement!;
    setInput(shell, 'filter-min', '200');
    setInput(shell, 'filter-max', '100');
    submit(shell, '#catalog-filters');
    harness.detectChanges();
    expect(shell.querySelector('#price-error')?.textContent).toContain('Minimum price');
    http.expectNone((candidate) => candidate.url === api);

    shell.querySelector<HTMLButtonElement>('.filter-header .text-button')!.click();
    harness.detectChanges();
    expect(shell.querySelector<HTMLInputElement>('#filter-min')?.value).toBe('');
    expect(shell.querySelector('#price-error')).toBeNull();
  });

  it('normalizes a catalog error and retries the same query to an honest empty state', async () => {
    const harness = await open('/products?search=missing');
    http
      .expectOne((candidate) => candidate.url === api)
      .flush({ Message: 'Catalog offline.' }, { status: 500, statusText: 'Error' });
    harness.detectChanges();
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.results [role=alert]')?.textContent).toContain('Catalog offline.');
    shell.querySelector<HTMLButtonElement>('.results app-content-state button')!.click();
    http
      .expectOne(
        (candidate) => candidate.url === api && candidate.params.get('search') === 'missing',
      )
      .flush(productPage());
    harness.detectChanges();
    expect(shell.querySelector('.results')?.textContent).toContain('No products match');
  });

  it('uses the detail route with one gallery request', async () => {
    const harness = await open('/products/17');
    http.expectOne(api + '/17').flush(productFixture());
    harness.detectChanges();
    await harness.fixture.whenStable();
    http.expectOne(api + '/17/images').flush([]);
    http.expectOne(api + '/17/specifications').flush([]);
    http.expectOne((candidate) => candidate.url === api + '/17/reviews').flush(productPage());
    http.expectOne(api + '/17/reviews/summary').flush({
      averageRating: 0,
      totalReviews: 0,
      fiveStarCount: 0,
      fourStarCount: 0,
      threeStarCount: 0,
      twoStarCount: 0,
      oneStarCount: 0,
    });
    harness.detectChanges();
    const shell = harness.routeNativeElement!;

    expect(shell.querySelector('h1')?.textContent).toBe('Catalog test product');
    expect(shell.querySelector('app-product-image')?.textContent).toContain('Image unavailable');
    expect(shell.querySelector('app-product-price')?.textContent).toContain('199.90\u00a0₾');
    http.expectNone((candidate) => candidate.url.includes('/images'));
  });

  it('uses one newest page for homepage products and the explicitly bounded offers section', async () => {
    const harness = await open('/');
    const discounted = productFixture({
      pricing: {
        originalPrice: 199.9,
        finalPrice: 149.9,
        discountAmount: 50,
        discountId: 2,
        discountName: 'Test offer',
        hasDiscount: true,
      },
    });
    http
      .expectOne(
        (candidate) =>
          candidate.url === api &&
          candidate.params.get('sortBy') === 'newest' &&
          candidate.params.get('pageSize') === '8',
      )
      .flush(productPage([discounted, productFixture({ id: 18 })], 1, 8));
    harness.detectChanges();

    const shell = harness.routeNativeElement!;
    expect(
      shell.querySelectorAll('section[aria-labelledby=latest-title] app-product-card'),
    ).toHaveLength(2);
    expect(
      shell.querySelectorAll('section[aria-labelledby=offers-title] app-product-card'),
    ).toHaveLength(1);
    expect(shell.querySelector('#offers-title')?.textContent).toContain('latest products');
    http.expectNone((candidate) => candidate.url.startsWith(api));
  });
});
