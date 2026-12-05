import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NavigationEnd, Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { filter, firstValueFrom } from 'rxjs';
import { environment } from '../environments/environment';
import { routes } from './app.routes';
import { authFixture } from './core/auth/auth.fixtures';
import { SESSION_KEY } from './core/auth/auth-session';
import { jwtInterceptor } from './core/auth/jwt.interceptor';
import { productPage } from './features/catalog/product.fixtures';
import { flushShopping } from './features/shopping/shopping.fixtures';
import { dashboardUrl, emptyDashboard } from './features/staff/dashboard/dashboard.fixtures';

const categoriesUrl = environment.apiBaseUrl + '/categories';
const productsUrl = environment.apiBaseUrl + '/products';

describe('Nexora routes', () => {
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

  it('shares one category request with the navigation and homepage', async () => {
    const harness = await RouterTestingHarness.create('/');
    http
      .expectOne((request) => request.url === productsUrl && request.params.get('pageSize') === '8')
      .flush(productPage([], 1, 8));
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('#categories')?.textContent).toContain('Loading categories');

    http
      .expectOne({ url: categoriesUrl, method: 'GET' })
      .flush([{ id: 1, name: 'Test category', description: null, imageUrl: null, parentId: null }]);
    harness.detectChanges();

    expect(shell.querySelector('#store-navigation')?.textContent).toContain('Test category');
    expect(shell.querySelector('#categories a')?.getAttribute('href')).toBe(
      '/products?categoryId=1',
    );
    await harness.navigateByUrl('/categories/1');
    http
      .expectOne(
        (request) => request.url === productsUrl && request.params.get('categoryId') === '1',
      )
      .flush(productPage());
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Products');
    expect(TestBed.inject(Router).url).toBe('/products?categoryId=1');
    http.expectNone(categoriesUrl);
  });

  it('offers a retry after an API error and displays an empty collection honestly', async () => {
    const harness = await RouterTestingHarness.create('/');
    http
      .expectOne((request) => request.url === productsUrl && request.params.get('pageSize') === '8')
      .flush(productPage([], 1, 8));
    const shell = harness.routeNativeElement!;
    http
      .expectOne(categoriesUrl)
      .flush(
        { Message: 'Categories could not be loaded.' },
        { status: 500, statusText: 'Server error' },
      );
    harness.detectChanges();

    expect(shell.querySelector('#categories [role=alert]')?.textContent).toContain(
      'Categories could not be loaded.',
    );
    shell.querySelector<HTMLButtonElement>('#categories button')?.click();
    http.expectOne(categoriesUrl).flush([]);
    harness.detectChanges();

    expect(shell.querySelector('#categories')?.textContent).toContain(
      'No categories are available',
    );
  });

  it('toggles storefront mobile navigation and returns keyboard focus on Escape', async () => {
    const harness = await RouterTestingHarness.create('/');
    http
      .expectOne((request) => request.url === productsUrl && request.params.get('pageSize') === '8')
      .flush(productPage([], 1, 8));
    http.expectOne(categoriesUrl).flush([]);
    const menu = harness.routeNativeElement!.querySelector<HTMLButtonElement>(
      'button[aria-controls="store-navigation"]',
    )!;
    expect(menu.getAttribute('aria-expanded')).toBe('false');

    menu.click();
    harness.detectChanges();
    expect(menu.getAttribute('aria-expanded')).toBe('true');

    const focusMenu = vi.spyOn(menu, 'focus');
    menu.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    harness.detectChanges();
    expect(menu.getAttribute('aria-expanded')).toBe('false');
    expect(focusMenu).toHaveBeenCalledOnce();
  });

  it('opens the dashboard by default and keeps the unknown staff route free of API requests', async () => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(['StoreManager'])));
    const harness = await RouterTestingHarness.create('/staff');
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('h1')?.textContent).toBe('Dashboard');
    expect(shell.querySelectorAll('#staff-navigation a')).toHaveLength(7);
    expect(shell.querySelector('#staff-navigation [aria-current=page]')?.textContent).toContain(
      'Dashboard',
    );
    http.expectOne({ method: 'GET', url: dashboardUrl }).flush(emptyDashboard);

    await harness.navigateByUrl('/staff/unknown');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Page not found');
    expect(harness.routeNativeElement?.textContent).toContain('This staff page is unavailable.');
    http.expectNone(() => true);
  });

  it.each(['/account', '/cart', '/wishlist', '/orders', '/staff/reviews', '/staff/unknown'])(
    'redirects a guest opening a protected route to sign-in',
    async (path) => {
      const harness = await RouterTestingHarness.create(path);
      http.expectOne(categoriesUrl).flush([]);
      const router = TestBed.inject(Router);
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
      expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(
        path === '/staff/unknown' ? null : path,
      );
    },
  );

  it('takes a Customer opening a staff route to access denied', async () => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(['Customer'])));
    const harness = await RouterTestingHarness.create('/staff/orders');
    http.expectOne(categoriesUrl).flush([]);
    flushShopping(http);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
  });

  it.each(['Admin', 'StoreManager'])(
    'keeps customer routes restricted for staff-only accounts',
    async (role) => {
      sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture([role])));
      const harness = await RouterTestingHarness.create('/cart');
      http.expectOne(categoriesUrl).flush([]);
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    },
  );

  it('honors multiple roles and keeps guest pages out of authenticated navigation', async () => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(['Admin', 'Customer'])));
    const harness = await RouterTestingHarness.create('/register');
    expect(TestBed.inject(Router).url).toBe('/staff/dashboard');
    http.expectOne({ method: 'GET', url: dashboardUrl }).flush(emptyDashboard);
    await harness.navigateByUrl('/orders');
    http.expectOne(categoriesUrl).flush([]);
    flushShopping(http);
    http
      .expectOne((request) => request.url === environment.apiBaseUrl + '/orders/my')
      .flush(productPage([], 1, 10));
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Your orders');
  });

  it('loads the authenticated account profile through /users/me', async () => {
    const session = authFixture(['StoreManager']);
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
    const harness = await RouterTestingHarness.create('/account');
    http.expectOne(categoriesUrl).flush([]);
    const profile = http.expectOne(environment.apiBaseUrl + '/users/me');
    expect(profile.request.headers.get('Authorization')).toBe('Bearer ' + session.token);
    profile.flush({
      id: session.userId,
      firstName: 'Profile',
      lastName: 'Fixture',
      email: session.email,
      roles: session.roles,
      createdAt: '0001-01-01T00:00:00',
    });
    harness.detectChanges();
    expect(harness.routeNativeElement?.querySelector('dl')?.textContent).toContain(
      'Profile Fixture',
    );
    expect(harness.routeNativeElement?.querySelector('dl')?.textContent).toContain(session.email);
  });

  it('submits a storewide search from a non-catalog page', async () => {
    const harness = await RouterTestingHarness.create('/login');
    http.expectOne(categoriesUrl).flush([]);
    const shell = harness.routeNativeElement!;
    const search = shell.querySelector<HTMLInputElement>('#product-search')!;
    search.value = '  headphones  ';
    search.dispatchEvent(new Event('input', { bubbles: true }));
    const router = TestBed.inject(Router);
    const navigation = firstValueFrom(
      router.events.pipe(filter((event) => event instanceof NavigationEnd)),
    );
    search.form!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await navigation;
    http
      .expectOne(
        (request) => request.url === productsUrl && request.params.get('search') === 'headphones',
      )
      .flush(productPage());
    expect(TestBed.inject(Router).url).toBe('/products?search=headphones');
  });

  it('preserves the development API check and reports results on the dedicated route', async () => {
    const harness = await RouterTestingHarness.create('/dev/api-check');
    http.expectOne({ url: categoriesUrl, method: 'GET' }).flush([]);
    harness.detectChanges();

    expect(harness.routeNativeElement?.textContent).toContain('Connected. Categories returned: 0.');
  });
});
