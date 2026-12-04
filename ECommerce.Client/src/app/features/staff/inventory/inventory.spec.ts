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
import { productFixture, productPage } from '../../catalog/product.fixtures';
import { ProductStatus } from '../../catalog/product.models';
import { flushShopping } from '../../shopping/shopping.fixtures';
import { StockDto, StockMovementDto, StockMovementType } from './inventory.models';

const api = environment.apiBaseUrl;
const list = api + '/products/admin';
const inventory = api + '/inventory/';
const detail = inventory + '17';
const history = detail + '/movements';
const screen = '/staff/inventory';
const product = productFixture({
  name: 'Warehouse headphones',
  stock: 40,
  status: ProductStatus.Inactive,
});
const category = { id: 1, parentId: null, name: 'Electronics', description: null, imageUrl: null };
const notFound = { status: 404, statusText: 'Not Found' };
const conflict = { status: 409, statusText: 'Conflict' };

function stock(quantity: number, id = 17): StockDto {
  return { productId: id, stock: quantity, minimumStock: 2, isLowStock: quantity <= 2 };
}

function movement(overrides: Partial<StockMovementDto> = {}): StockMovementDto {
  return {
    id: 31,
    productId: 17,
    type: StockMovementType.StockIn,
    quantityChange: 3,
    previousStock: 7,
    newStock: 10,
    reason: 'Counted delivery',
    performedByUserId: 4,
    createdAt: '2026-12-04T03:00:00',
    ...overrides,
  };
}

describe('Staff inventory', () => {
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

  async function open(path: string = screen + '/17', roles: readonly string[] = ['StoreManager']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    await settle(harness);
    return harness;
  }

  async function load(quantity = 7, movements: readonly StockMovementDto[] = []) {
    const harness = await open();
    const read = http.expectOne({ method: 'GET', url: detail });
    expect(read.request.headers.get('Authorization')).toBe('Bearer ' + authFixture().token);
    read.flush(stock(quantity));
    http.expectOne({ method: 'GET', url: history }).flush(movements);
    http.expectOne(list + '/17').flush(product);
    await settle(harness);
    return harness;
  }

  function button(shell: ParentNode, text: string): HTMLButtonElement {
    const found = [...shell.querySelectorAll('button')].find(
      (item) => item.textContent?.trim() === text,
    );
    expect(found, text).toBeDefined();
    return found!;
  }

  function input(shell: ParentNode, name: string, value: string) {
    const control = shell.querySelector<HTMLInputElement>('[formControlName="' + name + '"]')!;
    control.value = value;
    control.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function submit(shell: ParentNode) {
    shell
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  function openForm(harness: RouterTestingHarness, name: string, quantity: string, reason: string) {
    const shell = harness.routeNativeElement!;
    button(shell, name).click();
    harness.detectChanges();
    input(shell, 'quantity', quantity);
    input(shell, 'reason', reason);
    return shell;
  }

  async function checkStock(harness: RouterTestingHarness, quantity = 7) {
    await settle(harness);
    http.expectOne({ method: 'GET', url: detail }).flush(stock(quantity));
  }

  async function beginReconciliation(harness: RouterTestingHarness) {
    await settle(harness);
    expect(button(harness.routeNativeElement!, 'Start a new operation').disabled).toBe(true);
    expect(harness.routeNativeElement?.querySelector('app-stock-operation-form')).toBeNull();
  }

  it('keeps the targeted inventory return URL and makes no staff requests for guests', async () => {
    const harness = await open(screen + '/17', []);
    http.expectOne(api + '/categories').flush([]);
    const router = TestBed.inject(Router);
    expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(screen + '/17');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
    http.expectNone((request) => request.url.startsWith(list) || request.url.startsWith(inventory));
  });

  it('keeps Customer-only accounts out of both inventory routes', async () => {
    const harness = await open(screen, ['Customer']);
    http.expectOne(api + '/categories').flush([]);
    flushShopping(http);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    await harness.navigateByUrl(screen + '/17');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    http.expectNone((request) => request.url.startsWith(list) || request.url.startsWith(inventory));
  });

  it('uses server availability and URL filters and makes no per-product inventory requests', async () => {
    const harness = await open(screen + '?status=2&categoryId=1&inStock=true&pageSize=3', [
      'Admin',
    ]);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Loading inventory');
    http.expectOne(api + '/categories').flush([category]);
    const read = http.expectOne((request) => request.url === list);
    expect(read.request.params.get('status')).toBe('2');
    expect(read.request.params.get('categoryId')).toBe('1');
    expect(read.request.params.get('inStock')).toBe('true');
    const healthy = { ...product, stock: 3 };
    const low = { ...product, id: 18, name: 'Low stock fixture', stock: 2 };
    read.flush(productPage([healthy, low], 1, 3, 7));
    await settle(harness);
    expect(shell.textContent).toContain('Healthy stock');
    expect(shell.textContent).toContain('Low stock');
    expect(shell.textContent).toContain('Inactive');
    expect(
      shell
        .querySelector('a[aria-label="Manage stock for Warehouse headphones"]')
        ?.getAttribute('href'),
    ).toBe(screen + '/17');
    const next = [...shell.querySelectorAll('a')].find(
      (anchor) => anchor.textContent?.trim() === 'Next',
    )!;
    await harness.navigateByUrl(next.getAttribute('href')!);
    const page = http.expectOne((request) => request.url === list);
    expect(page.request.params.get('pageNumber')).toBe('2');
    expect(page.request.params.get('pageSize')).toBe('3');
    page.flush(productPage([low], 2, 3, 7));
    await settle(harness);
    input(shell, 'search', '  wireless  ');
    submit(shell);
    await settle(harness);
    const search = http.expectOne((request) => request.url === list);
    expect(search.request.params.get('search')).toBe('wireless');
    expect(search.request.params.get('pageNumber')).toBe('1');
    search.flush(productPage([], 1, 3));
    await settle(harness);
    expect(shell.textContent).toContain('No products match these filters.');
    http.expectNone((request) => request.url.startsWith(inventory));
  });

  it('retries a failed inventory overview and shows out-of-stock rows', async () => {
    const harness = await open(screen + '?inStock=false');
    const shell = harness.routeNativeElement!;
    http.expectOne(api + '/categories').flush([]);
    http.expectOne((request) => request.url === list).error(new ProgressEvent('error'));
    await settle(harness);
    expect(shell.textContent).toContain('Inventory could not be loaded.');
    button(shell, 'Try again').click();
    await settle(harness);
    const retry = http.expectOne((request) => request.url === list);
    expect(retry.request.params.get('inStock')).toBe('false');
    retry.flush(productPage([{ ...product, stock: 0 }]));
    await settle(harness);
    expect(shell.querySelector('app-stock-status')?.textContent).toContain('Out of stock');
  });

  it('uses authoritative stock and renders all movement types in server order', async () => {
    const types = [
      StockMovementType.Adjustment,
      StockMovementType.OrderCancelled,
      StockMovementType.OrderPlaced,
      StockMovementType.StockOut,
      StockMovementType.StockIn,
    ];
    const harness = await load(
      2,
      types.map((type, index) =>
        movement({
          id: 31 - index,
          type,
          quantityChange: index === 0 ? -5 : 3,
          reason: index === 1 ? null : 'Test reason',
          performedByUserId: index === 1 ? null : 4,
        }),
      ),
    );
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('h1')?.textContent).toBe(product.name);
    expect(shell.querySelector('[data-current-stock]')?.textContent?.trim()).toBe('2');
    expect(shell.querySelector('app-stock-status')?.textContent).toContain('Low stock');
    expect(shell.querySelector('a[href="/staff/products/17/edit"]')?.textContent).toContain(
      'minimum stock',
    );
    expect(
      [...shell.querySelectorAll('app-stock-movement-history h3')].map(
        (heading) => heading.textContent,
      ),
    ).toEqual(['Adjustment', 'Order cancelled', 'Order placed', 'Stock out', 'Stock in']);
    expect(shell.querySelector('time')?.getAttribute('datetime')).toBe('2026-12-04T03:00:00Z');
    const movements = [...shell.querySelectorAll('.movements li')];
    expect(movements[0].textContent).toContain('-5');
    expect(movements[1].textContent).toContain('+3');
    expect(movements[1].textContent).toContain('Order activity');
    expect(movements[1].textContent).not.toContain('User #');
    expect(movements[3].textContent).toContain('Manual operation');
    expect(movements[3].textContent).toContain('User #4');
  });

  it('handles invalid IDs and missing products', async () => {
    const harness = await open(screen + '/0');
    expect(harness.routeNativeElement?.textContent).toContain('Invalid product ID.');
    http.expectNone(() => true);
    await harness.navigateByUrl(screen + '/17');
    http.expectOne(list + '/17').flush(null, notFound);
    http.expectOne(detail).flush(null, notFound);
    http.expectOne(history).flush(null, notFound);
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('Product not found.');
  });

  it('retries stock and history independently and shows an empty history', async () => {
    const harness = await open();
    const shell = harness.routeNativeElement!;
    http.expectOne(list + '/17').flush(product);
    await settle(harness);
    expect(shell.textContent).toContain('Loading current stock');
    expect(shell.textContent).toContain('Loading stock movements');
    http.expectOne(detail).error(new ProgressEvent('error'));
    http.expectOne(history).error(new ProgressEvent('error'));
    await settle(harness);
    expect(shell.textContent).toContain('Stock could not be loaded.');
    expect(shell.textContent).toContain('Stock movements could not be loaded.');
    button(shell, 'Retry stock').click();
    button(shell, 'Retry history').click();
    await settle(harness);
    http.expectOne(detail).flush(stock(0));
    http.expectOne(history).flush([]);
    await settle(harness);
    expect(shell.textContent).toContain('No stock movements recorded yet.');
    expect(button(shell, 'Stock out').disabled).toBe(true);
    expect(button(shell, 'Stock in').disabled).toBe(false);
  });

  it('validates whole quantities, reason and the stock ceiling before a stock-in', async () => {
    const harness = await load(7);
    const shell = openForm(harness, 'Stock in', '1.5', '  ');
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('Enter a positive whole number');
    expect(shell.querySelector('#stock-reason-hint')?.classList).toContain('invalid');
    input(shell, 'quantity', '2147483647');
    input(shell, 'reason', 'a'.repeat(501));
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('The projected stock exceeds');
    expect(shell.querySelector('#stock-reason-hint')?.classList).toContain('invalid');
    input(shell, 'quantity', '1');
    submit(shell);
    http.expectNone(() => true);
  });

  it('receives stock on an inactive product, prevents repeats, and refreshes authoritative data', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Stock in', '3', '  Counted delivery  ');
    harness.detectChanges();
    expect(shell.querySelector('.projection div:last-child dt')?.textContent).toBe(
      'Projected stock',
    );
    expect(shell.querySelector('.projection div:last-child dd')?.textContent?.trim()).toBe('10');
    submit(shell);
    submit(shell);
    await checkStock(harness);
    const write = http.expectOne({ method: 'POST', url: detail + '/stock-in' });
    expect(write.request.body).toEqual({ quantity: 3, reason: 'Counted delivery' });
    submit(shell);
    expect(shell.textContent).not.toContain('Stock change saved');
    write.flush(movement());
    await settle(harness);
    http.expectOne(detail).flush(stock(11));
    http.expectOne(history).flush([movement()]);
    await settle(harness);
    expect(shell.querySelector('[data-current-stock]')?.textContent?.trim()).toBe('11');
    expect(shell.textContent).toContain('The operation recorded a stock level of 10');
    expect(shell.textContent).toContain('Counted delivery');
    http.expectNone((request) => request.method !== 'GET');
  });

  it('blocks over-removal, allows cancel, then sends a confirmed stock-out', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Stock out', '8', 'Damaged boxes');
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('Quantity exceeds the current stock.');
    http.expectNone(() => true);
    input(shell, 'quantity', '7');
    submit(shell);
    harness.detectChanges();
    button(shell.querySelector('app-staff-confirm')!, 'Cancel').click();
    await settle(harness);
    http.expectNone(() => true);
    submit(shell);
    harness.detectChanges();
    button(shell, 'Confirm removal').click();
    await checkStock(harness);
    const write = http.expectOne({ method: 'POST', url: detail + '/stock-out' });
    expect(write.request.body).toEqual({ quantity: 7, reason: 'Damaged boxes' });
    const removed = movement({ type: StockMovementType.StockOut, quantityChange: -7, newStock: 0 });
    write.flush(removed);
    await settle(harness);
    http.expectOne(detail).flush(stock(0));
    http.expectOne(history).flush([removed]);
    await settle(harness);
    expect(button(shell, 'Stock out').disabled).toBe(true);
  });

  it('sends an absolute adjustment to zero and blocks unchanged or negative stock', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Adjust stock', '-1', 'Cycle count');
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('Enter a whole number from zero');
    input(shell, 'quantity', '7');
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('different from the current stock');
    http.expectNone(() => true);
    input(shell, 'quantity', '0');
    submit(shell);
    harness.detectChanges();
    const difference = [...shell.querySelectorAll('.projection dt')].find(
      (term) => term.textContent === 'Quantity difference',
    );
    expect(difference?.nextElementSibling?.textContent?.trim()).toBe('-7');
    expect(shell.textContent).toContain('Set stock to 0?');
    http.expectNone(() => true);
    button(shell, 'Confirm adjustment').click();
    await checkStock(harness);
    const write = http.expectOne({ method: 'PUT', url: detail + '/adjust' });
    expect(write.request.body).toEqual({ newStock: 0, reason: 'Cycle count' });
    const adjusted = movement({
      type: StockMovementType.Adjustment,
      quantityChange: -7,
      newStock: 0,
    });
    write.flush(adjusted);
    await settle(harness);
    http.expectOne(detail).flush(stock(0));
    http.expectOne(history).flush([adjusted]);
    await settle(harness);
    expect(shell.querySelector('[data-current-stock]')?.textContent?.trim()).toBe('0');
  });

  it('detects changes since the form was opened and discards the confirmed intent', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Adjust stock', '4', 'Cycle count');
    submit(shell);
    harness.detectChanges();
    button(shell, 'Confirm adjustment').click();
    await checkStock(harness, 6);
    await beginReconciliation(harness);
    expect(shell.textContent).toContain('Stock changed since this operation was opened.');
    http.expectNone((request) => request.method !== 'GET');
    http.expectOne(detail).flush(stock(6));
    http.expectOne(history).flush([]);
    await settle(harness);
    button(shell, 'Start a new operation').click();
    await settle(harness);
    expect(shell.querySelector('[formControlName="quantity"]')).toBeNull();
    expect(shell.querySelector('[data-current-stock]')?.textContent?.trim()).toBe('6');
  });

  it.each(['Insufficient stock.', 'Stock was modified by another request. Please retry.'])(
    'reconciles HTTP 409 and displays %s',
    async (message) => {
      const harness = await load();
      const shell = openForm(harness, 'Stock out', '4', 'Removal fixture');
      submit(shell);
      harness.detectChanges();
      button(shell, 'Confirm removal').click();
      await checkStock(harness);
      http
        .expectOne({ method: 'POST', url: detail + '/stock-out' })
        .flush({ Message: message }, conflict);
      await beginReconciliation(harness);
      expect(shell.textContent).toContain(message);
      http.expectOne(detail).flush(stock(1));
      http.expectOne(history).flush([]);
      await settle(harness);
      expect(button(shell, 'Start a new operation').disabled).toBe(false);
      http.expectNone((request) => request.method !== 'GET');
    },
  );

  it('blocks retries after an ambiguous write until both reads reconcile and the operator acknowledges', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Stock in', '3', 'Delivery');
    submit(shell);
    await checkStock(harness);
    http.expectOne({ method: 'POST', url: detail + '/stock-in' }).error(new ProgressEvent('error'));
    await beginReconciliation(harness);
    expect(shell.textContent).toContain('The change could not be confirmed.');
    http.expectOne(detail).flush(stock(10));
    http.expectOne(history).error(new ProgressEvent('error'));
    await settle(harness);
    expect(button(shell, 'Start a new operation').disabled).toBe(true);
    button(shell, 'Retry history').click();
    await settle(harness);
    http.expectOne(history).flush([movement()]);
    await settle(harness);
    button(shell, 'Start a new operation').click();
    await settle(harness);
    expect(button(shell, 'Stock in').disabled).toBe(false);
    expect(shell.textContent).not.toContain('Stock change saved');
    http.expectNone((request) => request.method !== 'GET');
  });

  it('distinguishes a failed read before submission from an ambiguous mutation', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Stock in', '3', 'Delivery');
    submit(shell);
    await settle(harness);
    http.expectOne(detail).error(new ProgressEvent('error'));
    await beginReconciliation(harness);
    expect(shell.textContent).toContain('The stock check failed before submission.');
    expect(shell.textContent).not.toContain('The change could not be confirmed.');
    http.expectOne(detail).flush(stock(7));
    http.expectOne(history).flush([]);
    http.expectNone((request) => request.method !== 'GET');
  });

  it('cancels reads and the pre-submit check when the product route changes', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Stock in', '3', 'Delivery');
    submit(shell);
    await settle(harness);
    const oldCheck = http.expectOne(detail);
    await harness.navigateByUrl(screen + '/18');
    await settle(harness);
    expect(oldCheck.cancelled).toBe(true);
    http.expectOne(list + '/18').flush({ ...product, id: 18, name: 'Other product' });
    http.expectOne(inventory + '18').flush(stock(1, 18));
    http.expectOne(inventory + '18/movements').flush([]);
    await settle(harness);
    expect(shell.querySelector('h1')?.textContent).toBe('Other product');
    expect(shell.querySelector('[formControlName="quantity"]')).toBeNull();
    http.expectNone((request) => request.method !== 'GET');
  });

  it('re-reads availability through the public catalog when returning to the storefront', async () => {
    const harness = await load(0);
    await harness.navigateByUrl('/products');
    await settle(harness);
    http.expectOne(api + '/categories').flush([category]);
    http
      .expectOne((request) => request.url === api + '/products')
      .flush(productPage([{ ...product, stock: 0, status: ProductStatus.Active }]));
    await settle(harness);
    expect(harness.routeNativeElement?.querySelector('.availability')?.textContent).toContain(
      'Out of stock',
    );
  });

  it('cancels pending mutation observation and clears product data on account switch', async () => {
    const harness = await load();
    const shell = openForm(harness, 'Stock in', '3', 'Delivery');
    submit(shell);
    await checkStock(harness);
    const oldWrite = http.expectOne({ method: 'POST', url: detail + '/stock-in' });
    TestBed.inject(AuthService)
      .login({ email: 'other@example.test', password: 'FixturePassword1' })
      .subscribe();
    http
      .expectOne(api + '/auth/login')
      .flush({ ...authFixture(['Admin'], 'different.fixture.session'), userId: 72 });
    await settle(harness);
    expect(oldWrite.cancelled).toBe(true);
    expect(shell.textContent).not.toContain(product.name);
    http.expectOne(list + '/17').flush({ ...product, name: 'Fresh product' });
    http.expectOne(detail).flush(stock(1));
    http.expectOne(history).flush([]);
    await settle(harness);
    expect(shell.querySelector('h1')?.textContent).toBe('Fresh product');
    expect(shell.textContent).not.toContain('Stock change saved');
    expect(shell.querySelector('[formControlName="quantity"]')).toBeNull();
  });
});
