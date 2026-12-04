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
import {
  OrderDto,
  OrderStatus,
  OrderSummaryDto,
  PaymentMethod,
  PaymentStatus,
} from '../../orders/order.models';
import { flushShopping } from '../../shopping/shopping.fixtures';
import { emptyOrderFilters, parseOrderQuery } from './staff-order-query';

const api = environment.apiBaseUrl;
const orders = api + '/orders';
const orderUrl = orders + '/31';
const screen = '/staff/orders';
const conflict = { status: 409, statusText: 'Conflict' };
const sample: OrderDto = {
  id: 31,
  userId: 9,
  status: OrderStatus.Pending,
  paymentStatus: PaymentStatus.Pending,
  paymentMethod: PaymentMethod.CashOnDelivery,
  subtotal: 240,
  discountAmount: 20,
  shippingCost: 12,
  taxAmount: 8,
  totalAmount: 240,
  shippingAddress: {
    recipientName: 'Historical Recipient',
    addressLine: '12 Fixture Lane',
    city: 'Tbilisi',
    postalCode: '0100',
    country: 'Georgia',
    phoneNumber: '+995 000 000 000',
  },
  createdAt: '2026-12-04T08:00:00',
  updatedAt: null,
  items: [
    {
      id: 83,
      productId: 17,
      productName: 'Snapshot headphones',
      unitPrice: 120,
      quantity: 2,
      totalPrice: 240,
      discountAmount: 20,
      discountName: 'Recorded offer',
      finalTotalPrice: 220,
    },
  ],
};

function orderPage(
  items: readonly OrderSummaryDto[] = [],
  pageNumber = 1,
  totalCount = items.length,
): PagedResult<OrderSummaryDto> {
  return {
    items,
    totalCount,
    pageNumber,
    pageSize: 10,
    totalPages: Math.ceil(totalCount / 10),
    hasNextPage: pageNumber * 10 < totalCount,
    hasPreviousPage: pageNumber > 1,
  };
}

describe('Staff order filters', () => {
  it('includes the entire through date using consecutive local midnights', () => {
    const filters = { ...emptyOrderFilters, fromDate: '2026-03-08', toDate: '2026-03-08' };
    const result = parseOrderQuery(filters);
    expect(result.error).toBeNull();
    expect(result.query?.fromDate).toBe(new Date(2026, 2, 8, 0, 0).toISOString());
    expect(result.query?.toDate).toBe(new Date(2026, 2, 9, 0, 0).toISOString());
  });

  it('validates IDs, enum values, impossible dates, reversed ranges and paging', () => {
    for (const invalid of [
      { userId: '0' },
      { userId: '1e2' },
      { userId: '2147483648' },
      { status: '7' },
      { paymentStatus: '5' },
      { fromDate: '2026-02-29' },
      { toDate: '10000-01-01' },
      { fromDate: '2026-03-09', toDate: '2026-03-08' },
    ]) {
      expect(parseOrderQuery({ ...emptyOrderFilters, ...invalid }).query).toBeNull();
    }
    expect(parseOrderQuery(emptyOrderFilters, '0').query).toBeNull();
    expect(parseOrderQuery(emptyOrderFilters, '1', '101').query).toBeNull();
    expect(parseOrderQuery(emptyOrderFilters, '2147483647', '100').query?.pageSize).toBe(100);
  });
});

describe('Staff order management', () => {
  let http: HttpTestingController;

  beforeAll(() => {
    // jsdom has a dialog element without native interaction. Chrome covers modal behavior.
    Object.defineProperties(HTMLDialogElement.prototype, {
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
    Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal');
    Reflect.deleteProperty(HTMLDialogElement.prototype, 'close');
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

  async function open(path = screen + '/31', roles: readonly string[] = ['StoreManager']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    await settle(harness);
    return harness;
  }

  async function details(overrides: Partial<OrderDto> = {}) {
    const harness = await open();
    const request = http.expectOne({ method: 'GET', url: orderUrl });
    expect(request.request.headers.get('Authorization')).toBe('Bearer ' + authFixture().token);
    request.flush({ ...sample, ...overrides });
    await settle(harness);
    return harness;
  }

  function findButton(shell: ParentNode, label: string) {
    return [...shell.querySelectorAll('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    );
  }

  function button(shell: ParentNode, label: string) {
    const found = findButton(shell, label);
    expect(found, label).toBeDefined();
    return found!;
  }

  async function dialog(harness: RouterTestingHarness, label: string) {
    button(harness.routeNativeElement!, label).click();
    await settle(harness);
    const modal = harness.routeNativeElement!.querySelector<HTMLDialogElement>('dialog[open]');
    expect(modal, label).not.toBeNull();
    return modal!;
  }

  function setField(shell: ParentNode, name: string, value: string) {
    const control = shell.querySelector<HTMLInputElement | HTMLSelectElement>(
      '[formControlName="' + name + '"]',
    )!;
    control.value = value;
    control.dispatchEvent(
      new Event(control instanceof HTMLSelectElement ? 'change' : 'input', { bubbles: true }),
    );
  }

  function applyFilters(shell: ParentNode) {
    shell
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  it('preserves the staff detail return URL for guests without requesting orders', async () => {
    const harness = await open(screen + '/31', []);
    http.expectOne(api + '/categories').flush([]);
    const router = TestBed.inject(Router);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
    expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(screen + '/31');
    http.expectNone((request) => request.url.startsWith(orders));
  });

  it('denies Customer-only sessions on both staff order routes', async () => {
    const harness = await open(screen, ['Customer']);
    http.expectOne(api + '/categories').flush([]);
    flushShopping(http);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    await harness.navigateByUrl(screen + '/31');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    http.expectNone((request) => request.url.startsWith(orders));
  });

  it.each(['Admin', 'StoreManager'])('loads staff orders for %s', async (role) => {
    const harness = await open(screen, [role]);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Loading orders');
    http
      .expectOne((request) => request.method === 'GET' && request.url === orders)
      .flush(orderPage([{ ...sample, totalItems: 2 }]));
    await settle(harness);
    expect(shell.querySelector('.order-row')?.textContent).toContain('Customer #9');
    expect(shell.querySelector('.order-row')?.textContent).toContain('2 items');
    expect(shell.querySelector('.order-row')?.textContent).toContain('240.00');
    expect(shell.querySelector('a[aria-label="View order 31"]')?.getAttribute('href')).toBe(
      screen + '/31',
    );
  });

  it('sends only supported filters, uses server pagination and restores URL state', async () => {
    const firstUrl =
      screen + '?userId=9&status=2&paymentStatus=1&fromDate=2026-12-01&toDate=2026-12-02';
    const harness = await open(firstUrl);
    const shell = harness.routeNativeElement!;
    const request = http.expectOne((req) => req.url === orders);
    expect(
      Object.fromEntries(
        request.request.params.keys().map((key) => [key, request.request.params.get(key)]),
      ),
    ).toEqual({
      userId: '9',
      status: '2',
      paymentStatus: '1',
      pageNumber: '1',
      pageSize: '10',
      fromDate: new Date(2026, 11, 1).toISOString(),
      toDate: new Date(2026, 11, 3).toISOString(),
    });
    request.flush(orderPage([{ ...sample, status: OrderStatus.Confirmed, totalItems: 2 }], 1, 11));
    await settle(harness);
    const next = [...shell.querySelectorAll('a')].find(
      (anchor) => anchor.textContent?.trim() === 'Next',
    )!;
    await harness.navigateByUrl(next.getAttribute('href')!);
    const pageTwo = http.expectOne((req) => req.url === orders);
    expect(pageTwo.request.params.get('pageNumber')).toBe('2');
    expect(pageTwo.request.params.get('userId')).toBe('9');
    pageTwo.flush(orderPage([{ ...sample, id: 42, totalItems: 1 }], 2, 11));
    await settle(harness);
    expect(shell.textContent).toContain('Page 2 of 2');
    expect(shell.querySelector('a[aria-label="View order 42"]')?.getAttribute('href')).toContain(
      'pageNumber=2',
    );
    await harness.navigateByUrl(firstUrl);
    const restored = http.expectOne((req) => req.url === orders);
    expect(restored.request.params.get('pageNumber')).toBe('1');
    restored.flush(orderPage());
    await settle(harness);
    expect(shell.querySelector<HTMLInputElement>('[formControlName=userId]')?.value).toBe('9');
    expect(shell.querySelector<HTMLSelectElement>('[formControlName=status]')?.value).toBe('2');
  });

  it('prevents invalid filter requests, cancels stale reads and retries server errors', async () => {
    const harness = await open(screen + '?userId=-8');
    const shell = harness.routeNativeElement!;
    http.expectNone((request) => request.url === orders);
    expect(shell.textContent).toContain('positive whole customer user ID');
    setField(shell, 'userId', '9');
    setField(shell, 'paymentStatus', '3');
    applyFilters(shell);
    await settle(harness);
    const old = http.expectOne((request) => request.url === orders);
    expect(old.request.params.get('paymentStatus')).toBe('3');
    setField(shell, 'userId', '10');
    applyFilters(shell);
    await settle(harness);
    expect(old.cancelled).toBe(true);
    http
      .expectOne((request) => request.url === orders)
      .flush({ Message: 'Invalid date range.' }, { status: 400, statusText: 'Bad Request' });
    await settle(harness);
    expect(shell.textContent).toContain('Invalid date range.');
    button(shell, 'Try again').click();
    await settle(harness);
    const retry = http.expectOne((request) => request.url === orders);
    expect(retry.request.params.get('userId')).toBe('10');
    retry.flush(orderPage());
    await settle(harness);
    expect(shell.textContent).toContain('No orders match these filters.');
    button(shell, 'Clear filters').click();
    await settle(harness);
    const cleared = http.expectOne((request) => request.url === orders);
    expect(cleared.request.params.keys().sort()).toEqual(['pageNumber', 'pageSize']);
    cleared.flush(orderPage());
  });

  it('renders the shipping and pricing snapshot with reliable product links', async () => {
    const harness = await details();
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('address')?.textContent).toContain('Historical Recipient');
    expect(shell.querySelector('address')?.textContent).toContain('12 Fixture Lane');
    expect(shell.querySelector('address')?.textContent).toContain('+995 000 000 000');
    expect(shell.querySelector('time')?.getAttribute('datetime')).toBe('2026-12-04T08:00:00Z');
    const line = shell.querySelector('.order-lines li')!;
    expect(line.textContent).toContain('Snapshot headphones');
    expect(line.textContent).toContain('Recorded offer');
    expect(line.textContent).toContain('120.00');
    expect(line.textContent).toContain('220.00');
    expect(line.querySelector('a[href="/staff/products/17/edit"]')).not.toBeNull();
    expect(line.querySelector('a[href="/staff/inventory/17"]')).not.toBeNull();
    expect(shell.querySelector('.totals')?.textContent).toContain('12.00');
    expect(shell.querySelector('.totals')?.textContent).toContain('8.00');
    expect(shell.querySelector('.progress [aria-current]')?.textContent?.trim()).toBe('Pending');
    http.expectNone(
      (request) => request.url.includes('/products') || request.url.includes('/addresses'),
    );
  });

  it.each([
    [OrderStatus.Pending, 'Confirm order', OrderStatus.Confirmed, 'Confirmed'],
    [OrderStatus.Confirmed, 'Start processing', OrderStatus.Processing, 'Processing'],
    [OrderStatus.Processing, 'Mark as shipped', OrderStatus.Shipped, 'Shipped'],
  ] as const)(
    'allows the next transition from %s, and prevents overlap',
    async (before, action, after, label) => {
      const harness = await details({ status: before });
      const shell = harness.routeNativeElement!;
      const modal = await dialog(harness, action);
      http.expectNone((request) => request.method === 'PUT');
      const confirm = button(modal, 'Confirm change');
      confirm.click();
      confirm.click();
      const write = http.expectOne({ method: 'PUT', url: orderUrl + '/status' });
      expect(write.request.body).toEqual({ status: after });
      await settle(harness);
      expect(button(shell, action).disabled).toBe(true);
      expect(button(shell, 'Cancel order').disabled).toBe(true);
      expect(shell.textContent).not.toContain('Order status updated');
      write.flush({ ...sample, status: after });
      await settle(harness);
      expect(shell.querySelector('.progress [aria-current]')?.textContent?.trim()).toBe(label);
      expect(shell.textContent).toContain('Order status updated');
      http.expectNone({ method: 'GET', url: orderUrl });
    },
  );

  it.each([PaymentStatus.Pending, PaymentStatus.Paid])(
    'requires explicit cash receipt for positive orders with payment status %s',
    async (paymentStatus) => {
      const harness = await details({ status: OrderStatus.Shipped, paymentStatus });
      const shell = harness.routeNativeElement!;
      const modal = await dialog(harness, 'Mark as delivered');
      expect(modal.textContent).toContain('240.00');
      expect(modal.textContent).toContain(
        paymentStatus === PaymentStatus.Paid ? 'previous payment' : 'Amount to collect',
      );
      const confirm = button(modal, 'Confirm change');
      expect(confirm.disabled).toBe(true);
      confirm.click();
      http.expectNone((request) => request.method === 'PUT');
      modal.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
      harness.detectChanges();
      confirm.click();
      const write = http.expectOne({ method: 'PUT', url: orderUrl + '/status' });
      expect(write.request.body).toEqual({ status: OrderStatus.Delivered, paymentReceived: true });
      write.flush({ ...sample, status: OrderStatus.Delivered, paymentStatus: PaymentStatus.Paid });
      await settle(harness);
      expect(shell.querySelector('.progress [aria-current]')?.textContent?.trim()).toBe(
        'Delivered',
      );
      expect(shell.querySelector('[aria-label="Payment status: Paid"]')?.textContent?.trim()).toBe(
        'Paid',
      );
      expect(findButton(shell, 'Cancel order')).toBeUndefined();
      expect(findButton(shell, 'Mark as delivered')).toBeUndefined();
    },
  );

  it('delivers a zero-value order without claiming cash collection', async () => {
    const harness = await details({ status: OrderStatus.Shipped, totalAmount: 0 });
    const modal = await dialog(harness, 'Mark as delivered');
    expect(modal.textContent).toContain('There is nothing to collect');
    expect(modal.querySelector('input[type=checkbox]')).toBeNull();
    button(modal, 'Confirm change').click();
    const write = http.expectOne({ method: 'PUT', url: orderUrl + '/status' });
    expect(write.request.body).toEqual({ status: OrderStatus.Delivered });
    write.flush({
      ...sample,
      status: OrderStatus.Delivered,
      paymentStatus: PaymentStatus.Paid,
      totalAmount: 0,
    });
  });

  it('explains unsupported card delivery and offers no invalid transition', async () => {
    const harness = await details({
      status: OrderStatus.Shipped,
      paymentMethod: PaymentMethod.Card,
    });
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain(
      'Delivery confirmation is available for cash-on-delivery orders.',
    );
    expect(shell.textContent).toContain('Card');
    expect(findButton(shell, 'Mark as delivered')).toBeUndefined();
    expect(findButton(shell, 'Cancel order')).toBeUndefined();
  });

  it.each([PaymentStatus.Paid, PaymentStatus.Refunded])(
    'prevents cancellation for payment status %s',
    async (paymentStatus) => {
      const harness = await details({ status: OrderStatus.Processing, paymentStatus });
      const shell = harness.routeNativeElement!;
      expect(findButton(shell, 'Cancel order')).toBeUndefined();
      expect(button(shell, 'Mark as shipped').disabled).toBe(false);
    },
  );

  it('cancels an eligible Processing order after confirmation without making stock or cart writes', async () => {
    const harness = await details({
      status: OrderStatus.Processing,
      paymentStatus: PaymentStatus.Failed,
    });
    const shell = harness.routeNativeElement!;
    const first = await dialog(harness, 'Cancel order');
    expect(first.textContent).toContain('returns its items to inventory');
    expect(first.querySelector('button')).toBe(document.activeElement);
    first.dispatchEvent(new Event('cancel', { cancelable: true }));
    await settle(harness);
    expect(document.activeElement).toBe(button(shell, 'Cancel order'));
    http.expectNone((request) => request.method === 'PUT');
    const modal = await dialog(harness, 'Cancel order');
    button(modal, 'Confirm cancellation').click();
    const write = http.expectOne({ method: 'PUT', url: orderUrl + '/cancel' });
    expect(write.request.body).toBeNull();
    write.flush({ ...sample, status: OrderStatus.Cancelled, paymentStatus: PaymentStatus.Failed });
    await settle(harness);
    expect(shell.textContent).toContain('This order was cancelled.');
    expect(shell.querySelector('.progress')).toBeNull();
    expect(findButton(shell, 'Cancel order')).toBeUndefined();
    expect(findButton(shell, 'Mark as shipped')).toBeUndefined();
    http.expectNone(
      (request) => request.url.includes('/inventory') || request.url.includes('/cart'),
    );
  });

  it('refreshes a conflict and requires review before allowing a different action', async () => {
    const harness = await details({ status: OrderStatus.Processing });
    const shell = harness.routeNativeElement!;
    const modal = await dialog(harness, 'Cancel order');
    button(modal, 'Confirm cancellation').click();
    http
      .expectOne({ method: 'PUT', url: orderUrl + '/cancel' })
      .flush({ Message: 'This order has been shipped.' }, conflict);
    await settle(harness);
    expect(shell.textContent).toContain('This order has been shipped.');
    expect(button(shell, 'Acknowledge update').disabled).toBe(true);
    http.expectOne(orderUrl).flush({ ...sample, status: OrderStatus.Shipped });
    await settle(harness);
    expect(button(shell, 'Mark as delivered').disabled).toBe(true);
    expect(findButton(shell, 'Cancel order')).toBeUndefined();
    button(shell, 'Acknowledge update').click();
    await settle(harness);
    expect(button(shell, 'Mark as delivered').disabled).toBe(false);
    http.expectNone((request) => request.method === 'PUT');
  });

  it('does not replay a write after a network failure, and requires a successful refresh before review', async () => {
    const harness = await details();
    const shell = harness.routeNativeElement!;
    const modal = await dialog(harness, 'Confirm order');
    button(modal, 'Confirm change').click();
    http.expectOne({ method: 'PUT', url: orderUrl + '/status' }).error(new ProgressEvent('error'));
    await settle(harness);
    expect(shell.textContent).toContain('The operation may have succeeded.');
    http.expectOne({ method: 'GET', url: orderUrl }).error(new ProgressEvent('error'));
    await settle(harness);
    expect(button(shell, 'Acknowledge update').disabled).toBe(true);
    expect(shell.querySelector('address')).toBeNull();
    button(shell, 'Try again').click();
    await settle(harness);
    http
      .expectOne({ method: 'GET', url: orderUrl })
      .flush({ ...sample, status: OrderStatus.Confirmed });
    await settle(harness);
    expect(button(shell, 'Start processing').disabled).toBe(true);
    expect(button(shell, 'Acknowledge update').disabled).toBe(false);
    http.expectNone((request) => request.method === 'PUT');
  });

  it('handles invalid and missing identifiers and cancels a stale detail read', async () => {
    const harness = await open(screen + '/0');
    expect(harness.routeNativeElement?.textContent).toContain('Invalid order ID.');
    http.expectNone((request) => request.url.startsWith(orders));
    await harness.navigateByUrl(screen + '/31');
    const old = http.expectOne(orderUrl);
    await harness.navigateByUrl(screen + '/32');
    await settle(harness);
    expect(old.cancelled).toBe(true);
    http.expectOne(orders + '/32').flush(null, { status: 404, statusText: 'Not Found' });
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('Order not found.');
  });

  it('clears private order data and cancels pending writes when the staff account changes', async () => {
    const harness = await details();
    const modal = await dialog(harness, 'Confirm order');
    button(modal, 'Confirm change').click();
    const old = http.expectOne({ method: 'PUT', url: orderUrl + '/status' });
    TestBed.inject(AuthService)
      .login({ email: 'switch@example.test', password: 'FixturePassword1' })
      .subscribe();
    http
      .expectOne(api + '/auth/login')
      .flush({ ...authFixture(['Admin'], 'new.fixture.session'), userId: 23 });
    await settle(harness);
    expect(old.cancelled).toBe(true);
    expect(harness.routeNativeElement?.querySelector('address')).toBeNull();
    expect(harness.routeNativeElement?.querySelector('dialog')).toBeNull();
    const latest = http.expectOne(orderUrl);
    expect(latest.request.headers.get('Authorization')).toBe('Bearer new.fixture.session');
    latest.flush({
      ...sample,
      shippingAddress: { ...sample.shippingAddress, recipientName: 'Next fixture recipient' },
    });
    await settle(harness);
    expect(harness.routeNativeElement?.querySelector('address')?.textContent).toContain(
      'Next fixture recipient',
    );
    expect(harness.routeNativeElement?.textContent).not.toContain('Historical Recipient');
  });

  it.each([
    [401, 'Sign in'],
    [403, 'Access denied'],
  ] as const)('removes the order snapshot after HTTP %s', async (status, heading) => {
    const harness = await details();
    button(harness.routeNativeElement!, 'Refresh order').click();
    await settle(harness);
    http.expectOne(orderUrl).flush(null, { status, statusText: heading });
    await settle(harness);
    http.expectOne(api + '/categories').flush([]);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe(heading);
    expect(harness.routeNativeElement?.textContent).not.toContain('Historical Recipient');
    http.expectNone((request) => request.url.startsWith(orders));
  });
});
