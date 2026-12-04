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
import { productPage } from '../../catalog/product.fixtures';
import { flushShopping } from '../../shopping/shopping.fixtures';
import { dashboardUrl, emptyDashboard } from './dashboard.fixtures';
import { DashboardDto } from './dashboard.models';

const api = environment.apiBaseUrl;
const sample: DashboardDto = {
  totalProducts: 38,
  activeProducts: 31,
  inactiveProducts: 7,
  lowStockProducts: 15,
  outOfStockProducts: 4,
  totalCustomers: 126,
  totalOrders: 50,
  pendingOrders: 5,
  confirmedOrders: 6,
  processingOrders: 3,
  shippedOrders: 8,
  deliveredOrders: 24,
  cancelledOrders: 4,
  totalPaidSales: 12824.6,
  lowStockItems: [
    {
      productId: 2,
      productName: 'Wireless headphones',
      stock: 0,
      minimumStock: 4,
      isOutOfStock: true,
    },
    {
      productId: 3,
      productName: 'USB-C travel hub',
      stock: 2,
      minimumStock: 5,
      isOutOfStock: false,
    },
  ],
};

describe('Staff dashboard', () => {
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

  async function settle(harness: RouterTestingHarness) {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function open(roles: readonly string[] = ['Admin'], path = '/staff/dashboard') {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    await settle(harness);
    return harness;
  }

  function getSummary() {
    return http.expectOne({ method: 'GET', url: dashboardUrl });
  }

  function refresh(harness: RouterTestingHarness) {
    return harness.routeNativeElement!.querySelector<HTMLButtonElement>('button.refresh')!;
  }

  function metrics(shell: HTMLElement) {
    return [...shell.querySelectorAll('app-dashboard-summary-card')].map((card) => [
      card.querySelector('h3')?.textContent,
      card.querySelector('p')?.textContent,
    ]);
  }

  it.each(['Admin', 'StoreManager'])('allows %s and uses the real GET contract', async (role) => {
    const harness = await open([role], '/staff');
    expect(TestBed.inject(Router).url).toBe('/staff/dashboard');
    expect(harness.routeNativeElement?.textContent).toContain('Loading dashboard');
    expect(metrics(harness.routeNativeElement!)).toEqual([]);
    expect(refresh(harness).disabled).toBe(true);
    const request = getSummary();
    expect(request.request.body).toBeNull();
    expect(request.request.params.keys()).toEqual([]);
    expect(request.request.headers.has('Authorization')).toBe(true);
    request.flush(emptyDashboard);
    await settle(harness);
    expect(refresh(harness).disabled).toBe(false);
  });

  it('redirects guests and preserves the safe dashboard return URL', async () => {
    const harness = await open([]);
    http.expectOne(api + '/categories').flush([]);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
    const router = TestBed.inject(Router);
    expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe('/staff/dashboard');
    http.expectNone(dashboardUrl);
  });

  it('blocks Customer-only sessions before sending any dashboard request', async () => {
    const harness = await open(['Customer']);
    http.expectOne(api + '/categories').flush([]);
    flushShopping(http);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    http.expectNone(dashboardUrl);
  });

  it('renders the supplied totals, GEL, order distribution and stock preview in response order', async () => {
    const harness = await open();
    getSummary().flush(sample);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(metrics(shell)).toEqual([
      ['Total paid sales', '12,824.60\u00a0₾'],
      ['Total orders', '50'],
      ['Total customers', '126'],
      ['Total products', '38'],
      ['Low stock', '15'],
      ['Out of stock', '4'],
    ]);
    expect(shell.querySelector('.product-status')?.textContent).toContain('31');
    expect(shell.querySelector('.product-status')?.textContent).toContain('7');
    expect(shell.querySelector('.stock-note')?.textContent).toContain(
      'includes products with zero stock',
    );
    const rows = [...shell.querySelectorAll('.chart-row')];
    expect(rows.map((row) => row.querySelector('dt a')?.textContent)).toEqual([
      'Pending',
      'Confirmed',
      'Processing',
      'Shipped',
      'Delivered',
      'Cancelled',
    ]);
    expect(rows[0].querySelector('dt a')?.getAttribute('href')).toBe('/staff/orders?status=1');
    expect(rows[5].querySelector('dt a')?.getAttribute('href')).toBe('/staff/orders?status=6');
    expect(rows.map((row) => row.querySelector('.count')?.textContent)).toEqual([
      '5',
      '6',
      '3',
      '8',
      '24',
      '4',
    ]);
    expect(rows[0].querySelector<HTMLElement>('.track span')?.style.width).toBe('10%');
    expect(rows[0].querySelector('.track')?.getAttribute('aria-hidden')).toBe('true');
    const items = [...shell.querySelectorAll('.stock-list li')];
    expect(items.map((item) => item.querySelector('strong')?.textContent)).toEqual([
      'Wireless headphones',
      'USB-C travel hub',
    ]);
    expect(items[0].querySelector('.stock-status')?.textContent?.trim()).toBe('Out of stock');
    expect(items[1].querySelector('.stock-status')?.textContent?.trim()).toBe('Low stock');
    expect([...items[1].querySelectorAll('dd')].map((field) => field.textContent)).toEqual([
      '2',
      '5',
    ]);
    expect(shell.textContent).toContain('Up to 10');
    expect(shell.querySelector('.inventory-link a')?.getAttribute('href')).toBe('/staff/inventory');
    expect(items[0].querySelector('a')?.getAttribute('href')).toBe('/staff/inventory/2');
  });

  it('shows backend zeroes and an empty low-stock list without invalid chart widths', async () => {
    const harness = await open();
    getSummary().flush(emptyDashboard);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(metrics(shell).map(([, value]) => value)).toEqual([
      '0.00\u00a0₾',
      '0',
      '0',
      '0',
      '0',
      '0',
    ]);
    expect(shell.textContent).toContain('No orders yet');
    expect(shell.textContent).toContain('No low-stock products');
    expect(
      [...shell.querySelectorAll<HTMLElement>('.track span')].map((bar) => bar.style.width),
    ).toEqual(Array(6).fill('0%'));
    expect(shell.querySelector('.stock-list')).toBeNull();
  });

  it('preserves the last summary during refresh and suppresses overlapping refreshes', async () => {
    const harness = await open();
    getSummary().flush(sample);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    refresh(harness).click();
    refresh(harness).click();
    const pending = getSummary();
    harness.detectChanges();
    expect(refresh(harness).disabled).toBe(true);
    expect(shell.textContent).toContain('Refreshing dashboard');
    expect(metrics(shell)[1][1]).toBe('50');
    pending.flush({ ...sample, totalOrders: 51, pendingOrders: 6 });
    await settle(harness);
    expect(metrics(shell)[1][1]).toBe('51');
    expect(refresh(harness).disabled).toBe(false);
    expect(shell.querySelector('.notice')).toBeNull();
  });

  it('warns when a failed refresh leaves the prior figures on screen', async () => {
    const harness = await open();
    getSummary().flush(sample);
    await settle(harness);
    refresh(harness).click();
    getSummary().flush(
      { Message: 'The summary query failed.' },
      { status: 500, statusText: 'Server Error' },
    );
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.warning-notice[role=alert]')?.textContent).toContain(
      'may be out of date',
    );
    expect(shell.querySelector('.warning-notice')?.textContent).toContain(
      'The summary query failed',
    );
    expect(metrics(shell)[1][1]).toBe('50');
    expect(refresh(harness).disabled).toBe(false);
    refresh(harness).click();
    getSummary().flush(emptyDashboard);
    await settle(harness);
    expect(shell.querySelector('.warning-notice')).toBeNull();
  });

  it('retries an initial network failure and rejects incomplete results without fabricated zeroes', async () => {
    const harness = await open();
    getSummary().error(new ProgressEvent('error'));
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Dashboard could not be loaded');
    expect(metrics(shell)).toEqual([]);
    shell.querySelector<HTMLButtonElement>('app-content-state button')!.click();
    const { totalOrders, ...incomplete } = sample;
    getSummary().flush(incomplete);
    await settle(harness);
    expect(shell.textContent).toContain('incomplete or invalid dashboard summary');
    expect(metrics(shell)).toEqual([]);
    refresh(harness).click();
    getSummary().flush(emptyDashboard);
    await settle(harness);
    expect(metrics(shell)).toHaveLength(6);
  });

  it('cancels the request when leaving for inventory and reloads the summary when revisited', async () => {
    const harness = await open();
    const pending = getSummary();
    await harness.navigateByUrl('/staff/inventory');
    await settle(harness);
    expect(pending.cancelled).toBe(true);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Inventory');
    http.expectNone(dashboardUrl);
    http.expectOne(api + '/categories').flush([]);
    http.expectOne((request) => request.url === api + '/products/admin').flush(productPage());
    await harness.navigateByUrl('/staff/dashboard');
    getSummary().flush(sample);
    await settle(harness);
    expect(harness.routeNativeElement?.querySelector('.stock-list')?.textContent).toContain(
      'Wireless headphones',
    );
  });

  it('clears data after session expiration and uses the existing sign-in flow', async () => {
    const harness = await open();
    getSummary().flush(sample);
    await settle(harness);
    refresh(harness).click();
    getSummary().flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle(harness);
    http.expectOne(api + '/categories').flush([]);
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fstaff%2Fdashboard');
    expect(metrics(harness.routeNativeElement!)).toEqual([]);
  });

  it('discards the previous operator’s data even if their refresh responds during account switching', async () => {
    const harness = await open();
    getSummary().flush(sample);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    refresh(harness).click();
    const old = getSummary();
    TestBed.inject(AuthService)
      .login({ email: 'different@example.test', password: 'FixturePassword1' })
      .subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(['StoreManager']), userId: 5 });
    old.flush({ ...sample, totalOrders: 987 });
    await settle(harness);
    expect(metrics(shell)).toEqual([]);
    expect(shell.textContent).toContain('Loading dashboard');
    getSummary().flush(emptyDashboard);
    await settle(harness);
    expect(metrics(shell)[1][1]).toBe('0');
  });

  it('cancels staff requests and removes dashboard content on sign-out', async () => {
    const harness = await open();
    const pending = getSummary();
    harness
      .routeNativeElement!.querySelector<HTMLButtonElement>('button[aria-label="Sign out"]')!
      .click();
    await settle(harness);
    http.expectOne(api + '/categories').flush([]);
    http.expectOne((request) => request.url === api + '/products').flush(productPage());
    expect(pending.cancelled).toBe(true);
    expect(TestBed.inject(Router).url).toBe('/');
    expect(harness.routeNativeElement?.querySelector('app-dashboard-page')).toBeNull();
    http.expectNone(dashboardUrl);
  });
});
