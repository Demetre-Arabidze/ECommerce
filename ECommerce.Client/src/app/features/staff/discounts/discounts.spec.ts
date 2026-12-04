import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
  TestRequest,
} from '@angular/common/http/testing';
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
import { cartResponse, flushShopping } from '../../shopping/shopping.fixtures';
import { pricePreview, validDiscountValue } from './discount-money';
import { laterThan, localMinute, promotionStatus, scheduleTime } from './discount-schedule';
import { DiscountType, SaveDiscountDto } from './discount.models';
import { DiscountsApi } from './discounts-api';

const api = environment.apiBaseUrl;
const discounts = api + '/discounts';
const detail = discounts + '/11';
const products = api + '/products/admin';
const categories = api + '/categories';
const screen = '/staff/discounts';
const fixture = {
  id: 11,
  name: 'Studio weekend',
  description: 'Fixture promotion',
  type: DiscountType.Percentage,
  value: 25,
  productId: null,
  productName: null,
  categoryId: null,
  categoryName: null,
  startDate: '2026-01-02T09:10:11.1234567',
  endDate: '2099-01-02T09:10:33.7654321',
  isActive: true,
  createdAt: '2026-01-01T12:00:00',
};
const startInput = '2026-12-04T09:15';
const endInput = '2026-12-04T17:30';
const category = { id: 7, name: 'Speakers', parentId: null, description: null, imageUrl: null };
const product = productFixture({
  name: 'Retired studio headphones',
  status: ProductStatus.Inactive,
});
const notFound = { status: 404, statusText: 'Not Found' };
const conflict = { status: 409, statusText: 'Conflict' };

describe('Discount validation, scheduling and preview', () => {
  it('matches storage precision, rejects invalid values and maintains fixed amount precision', () => {
    expect(validDiscountValue('100', DiscountType.Percentage)).toBe('100.00');
    expect(validDiscountValue('100.01', DiscountType.Percentage)).toBeNull();
    for (const invalid of ['', '0', '-1', '123.123', '1e2', '10000000000000000']) {
      expect(validDiscountValue(invalid, DiscountType.FixedAmount)).toBeNull();
    }
    expect(validDiscountValue('9999999999999999.99', DiscountType.FixedAmount)).toBe(
      '9999999999999999.99',
    );
  });

  it('rounds percentage savings away from zero and caps fixed discounts at the unit price', () => {
    expect(pricePreview('10.05', '10', DiscountType.Percentage)).toEqual({
      savings: '1.01',
      final: '9.04',
    });
    expect(pricePreview('5', '10', DiscountType.FixedAmount)).toEqual({
      savings: '5.00',
      final: '0.00',
    });
    expect(pricePreview('0', '10', DiscountType.FixedAmount)).toEqual({
      savings: '0.00',
      final: '0.00',
    });
    expect(pricePreview('9999999999999999.99', '0.01', DiscountType.FixedAmount)?.final).toBe(
      '9999999999999999.98',
    );
  });

  it('uses inclusive start and exclusive end, with the stored disabled flag taking precedence', () => {
    const startDate = '2026-12-05T08:00:00';
    const endDate = '2026-12-05T09:00:00';
    const discount = { ...fixture, value: '25.00', startDate, endDate } as const;
    const start = Date.parse(startDate + 'Z');
    const end = Date.parse(endDate + 'Z');
    expect(promotionStatus(discount, start - 1)).toBe('scheduled');
    expect(promotionStatus(discount, start)).toBe('active');
    expect(promotionStatus(discount, end - 1)).toBe('active');
    expect(promotionStatus(discount, end)).toBe('expired');
    expect(promotionStatus({ ...discount, isActive: false }, start)).toBe('disabled');
  });

  it('converts wall times, rejects bad dates and preserves saved fractional seconds', () => {
    expect(scheduleTime(startInput).time).toBe(new Date(2026, 11, 4, 9, 15).toISOString());
    const original = fixture.startDate;
    expect(scheduleTime(localMinute(original), original).time).toBe(original + 'Z');
    expect(scheduleTime('2026-02-29T09:15').issue).toBeTruthy();
    expect(scheduleTime('2026-12-04T24:01').issue).toBeTruthy();
    expect(laterThan('2026-12-04T09:15:00.0000002Z', '2026-12-04T09:15:00.0000001Z')).toBe(true);
    expect(laterThan('2026-12-04T09:14:00Z', '2026-12-04T09:15:00Z')).toBe(false);
  });
});

describe('Staff discount management', () => {
  let http: HttpTestingController;

  beforeAll(() => {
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

  async function open(path = screen, roles: readonly string[] = ['StoreManager']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    await settle(harness);
    return harness;
  }

  async function edit(roles: readonly string[] = ['StoreManager'], saved: object = fixture) {
    const harness = await open(screen + '/11/edit', roles);
    http.expectOne({ method: 'GET', url: detail }).flush(saved);
    await settle(harness);
    return harness;
  }

  function findButton(shell: ParentNode, label: string) {
    return [...shell.querySelectorAll('button')].find((item) => item.textContent?.trim() === label);
  }

  function button(shell: ParentNode, label: string) {
    const found = findButton(shell, label);
    expect(found, label).toBeDefined();
    return found!;
  }

  function input(shell: ParentNode, name: string, value: string) {
    const field = shell.querySelector<HTMLInputElement>('[formControlName="' + name + '"]')!;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function select(shell: ParentNode, name: string, label: string) {
    const field = shell.querySelector<HTMLSelectElement>('select[formControlName="' + name + '"]')!;
    field.value = [...field.options].find((option) => option.textContent?.trim() === label)!.value;
    field.dispatchEvent(new Event('change', { bubbles: true }));
  }

  function submit(shell: ParentNode) {
    shell
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  function fill(harness: RouterTestingHarness, value = '12.50') {
    const shell = harness.routeNativeElement!;
    input(shell, 'name', '  Winter fixture  ');
    input(shell, 'value', value);
    input(shell, 'startDate', startInput);
    input(shell, 'endDate', endInput);
    return shell;
  }

  function json(request: TestRequest) {
    expect(request.request.headers.get('Content-Type')).toBe('application/json');
    expect(typeof request.request.body).toBe('string');
    return JSON.parse(request.request.body);
  }

  async function save(harness: RouterTestingHarness) {
    const shell = harness.routeNativeElement!;
    submit(shell);
    await settle(harness);
    const confirm = button(shell.querySelector('dialog[open]')!, 'Save discount');
    confirm.click();
    return confirm;
  }

  it('preserves an exact decimal JSON number in requests and responses', () => {
    const service = TestBed.inject(DiscountsApi);
    const request: SaveDiscountDto = {
      name: fixture.name,
      description: fixture.description,
      productId: null,
      categoryId: null,
      startDate: fixture.startDate + 'Z',
      endDate: fixture.endDate + 'Z',
      isActive: true,
      value: '9999999999999999.99',
      type: DiscountType.FixedAmount,
    };
    let returned: string | undefined;
    service.create(request).subscribe((result) => {
      returned = result.value;
    });
    const post = http.expectOne({ method: 'POST', url: discounts });
    expect(post.request.body).toContain('"value":9999999999999999.99');
    expect(post.request.body).not.toContain('"value":"');
    post.flush(JSON.stringify(fixture).replace('"value":25', '"value":9999999999999999.99'), {
      status: 201,
      statusText: 'Created',
    });
    expect(returned).toBe('9999999999999999.99');
  });

  it('protects guest editor URLs and makes no discount requests', async () => {
    const harness = await open(screen + '/11/edit', []);
    http.expectOne(categories).flush([]);
    const router = TestBed.inject(Router);
    expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(screen + '/11/edit');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
    http.expectNone((request) => request.url.startsWith(discounts));
  });

  it('denies Customer-only sessions for the list and creation route', async () => {
    const harness = await open(screen, ['Customer']);
    http.expectOne(categories).flush([]);
    flushShopping(http);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    await harness.navigateByUrl(screen + '/new');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    http.expectNone((request) => request.url.startsWith(discounts));
  });

  it.each(['Admin', 'StoreManager'])(
    'loads the complete authorized collection for %s',
    async (role) => {
      const harness = await open(screen, [role]);
      const shell = harness.routeNativeElement!;
      expect(shell.textContent).toContain('Loading discounts');
      const read = http.expectOne({ method: 'GET', url: discounts });
      expect(read.request.params.keys()).toEqual([]);
      expect(read.request.headers.get('Authorization')).toBe('Bearer ' + authFixture().token);
      read.flush([fixture]);
      await settle(harness);
      expect(shell.querySelector('.promotion')?.textContent).toContain('Studio weekend');
      expect(shell.querySelector('.promotion')?.textContent).toContain('25%');
      expect(shell.querySelector('.promotion')?.textContent).toContain('Entire store');
    },
  );

  it('filters and pages the complete response, with distinct scheduled, active, expired and disabled labels', async () => {
    const harness = await open();
    const shell = harness.routeNativeElement!;
    http.expectOne(discounts).flush([
      fixture,
      {
        ...fixture,
        id: 12,
        name: 'Speaker launch',
        type: 2,
        value: 8.5,
        categoryId: 7,
        categoryName: 'Speakers',
        startDate: '2098-01-01T00:00:00',
      },
      { ...fixture, id: 13, name: 'Archived fixture', endDate: '2026-01-03T00:00:00' },
      { ...fixture, id: 14, name: 'Off fixture', isActive: false },
      ...Array.from({ length: 7 }, (_, index) => ({
        ...fixture,
        id: 20 + index,
        name: 'Page row ' + index,
      })),
    ]);
    await settle(harness);
    expect(shell.querySelector('.results')?.textContent).toContain('11 of 11');
    expect(shell.querySelectorAll('.promotion')).toHaveLength(10);
    expect(
      [...shell.querySelectorAll('app-promotion-badge')]
        .slice(0, 4)
        .map((badge) => badge.textContent?.trim()),
    ).toEqual(['Active', 'Scheduled', 'Expired', 'Disabled']);
    expect(shell.querySelectorAll('.promotion')[1].textContent).toContain('8.50');
    button(shell, 'Next').click();
    await settle(harness);
    expect(shell.querySelectorAll('.promotion')).toHaveLength(1);
    input(shell, 'search', 'speaker');
    select(shell, 'type', 'Fixed amount');
    select(shell, 'status', 'Scheduled');
    select(shell, 'target', 'Specific category');
    submit(shell);
    await settle(harness);
    expect(shell.querySelector('.results')?.textContent).toContain('1 of 11');
    expect(shell.querySelector('.promotion')?.textContent).toContain('Speaker launch');
    expect(shell.querySelector('.promotion')?.textContent).toContain('Speakers');
    input(shell, 'search', 'No match');
    submit(shell);
    await settle(harness);
    expect(shell.textContent).toContain('No discounts match these filters.');
    http.expectNone((request) => request.url.startsWith(discounts));
  });

  it('retries the list and reports an empty API response', async () => {
    const harness = await open();
    const shell = harness.routeNativeElement!;
    http.expectOne(discounts).flush({ Message: 'Fixture API error.' }, conflict);
    await settle(harness);
    expect(shell.textContent).toContain('Fixture API error.');
    button(shell, 'Try again').click();
    await settle(harness);
    http.expectOne(discounts).flush([]);
    await settle(harness);
    expect(shell.textContent).toContain('No discounts have been created.');
  });

  it('creates a storewide discount with local UTC times and prevents duplicate submission', async () => {
    const harness = await open(screen + '/new');
    const shell = fill(harness);
    const confirm = await save(harness);
    confirm.click();
    const post = http.expectOne({ method: 'POST', url: discounts });
    expect(json(post)).toEqual({
      name: 'Winter fixture',
      description: null,
      type: 1,
      value: 12.5,
      productId: null,
      categoryId: null,
      startDate: new Date(2026, 11, 4, 9, 15).toISOString(),
      endDate: new Date(2026, 11, 4, 17, 30).toISOString(),
      isActive: true,
    });
    submit(shell);
    expect(shell.textContent).not.toContain('Discount saved.');
    post.flush({ ...fixture, id: 22, ...json(post) }, { status: 201, statusText: 'Created' });
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe(screen + '/22/edit');
    http.expectOne({ method: 'GET', url: discounts + '/22' }).flush({ ...fixture, id: 22 });
  });

  it('blocks missing or invalid values, reversed schedules and missing targets before writing', async () => {
    const harness = await open(screen + '/new');
    const shell = fill(harness, '100.01');
    input(shell, 'endDate', '2026-12-04T08:00');
    select(shell, 'target', 'Specific category');
    submit(shell);
    await settle(harness);
    http.expectOne(categories).flush([category]);
    expect(shell.textContent).toContain('The end time must be later');
    expect(shell.textContent).toContain('Choose a category.');
    expect(shell.querySelector('dialog')).toBeNull();
    await settle(harness);
    input(shell, 'endDate', endInput);
    select(shell, 'categoryId', 'Speakers');
    input(shell, 'value', '');
    submit(shell);
    await settle(harness);
    expect(shell.querySelector('#discount-value-hint')?.classList.contains('invalid')).toBe(true);
    http.expectNone((request) => request.method !== 'GET');
  });

  it('paginates and cancels product searches, allows inactive targets, and clears them when targeting a category', async () => {
    const harness = await open(screen + '/new');
    const shell = fill(harness);
    select(shell, 'target', 'Specific product');
    await settle(harness);
    const first = http.expectOne((request) => request.url === products);
    expect(first.request.params.get('status')).toBeNull();
    expect(first.request.params.get('pageSize')).toBe('5');
    first.flush(productPage([product], 1, 5, 7));
    await settle(harness);
    button(shell, 'Next products').click();
    await settle(harness);
    const oldPage = http.expectOne((request) => request.url === products);
    expect(oldPage.request.params.get('pageNumber')).toBe('2');
    const search = shell.querySelector<HTMLInputElement>('app-discount-product-picker input')!;
    search.value = 'retired';
    search.dispatchEvent(new Event('input', { bubbles: true }));
    button(shell, 'Search products').click();
    await settle(harness);
    expect(oldPage.cancelled).toBe(true);
    const lookup = http.expectOne((request) => request.url === products);
    expect(lookup.request.params.get('search')).toBe('retired');
    lookup.flush(productPage([product], 1, 5));
    await settle(harness);
    button(shell, 'Select').click();
    await settle(harness);
    expect(shell.querySelector('.selected')?.textContent).toContain(product.name);
    select(shell, 'target', 'Specific category');
    await settle(harness);
    http.expectOne(categories).flush([category]);
    await settle(harness);
    select(shell, 'categoryId', 'Speakers');
    await save(harness);
    const write = http.expectOne({ method: 'POST', url: discounts });
    expect(json(write)).toMatchObject({ categoryId: 7, productId: null });
    write.flush(
      { Message: 'Category was removed.', errors: { categoryId: ['Choose a category.'] } },
      notFound,
    );
    await settle(harness);
    expect(shell.textContent).toContain('Category was removed.');
    expect(shell.textContent).toContain('Choose a category.');
  });

  it('saves an exclusive product target and labels a fixed-amount price preview', async () => {
    const harness = await open(screen + '/new');
    const shell = fill(harness, '125');
    select(shell, 'type', 'Fixed amount');
    select(shell, 'target', 'Specific category');
    await settle(harness);
    http.expectOne(categories).flush([category]);
    await settle(harness);
    select(shell, 'categoryId', 'Speakers');
    select(shell, 'target', 'Specific product');
    await settle(harness);
    http.expectOne((request) => request.url === products).flush(productPage([product], 1, 5));
    await settle(harness);
    button(shell, 'Select').click();
    const price = shell.querySelector<HTMLInputElement>('app-discount-price-preview input')!;
    price.value = '40.05';
    price.dispatchEvent(new Event('input', { bubbles: true }));
    await settle(harness);
    expect(shell.querySelector('.preview')?.textContent).toContain('40.05');
    expect(shell.querySelector('.preview')?.textContent).toContain('0.00');
    await save(harness);
    const write = http.expectOne({ method: 'POST', url: discounts });
    expect(json(write)).toMatchObject({ productId: 17, categoryId: null, type: 2, value: 125 });
    write.flush({ Message: 'Invalid discount value.' }, { status: 400, statusText: 'Bad Request' });
  });

  it.each([true, false])(
    'sets IsActive from %s through PUT while preserving saved schedule and target',
    async (isActive) => {
      const saved = { ...fixture, isActive, productId: 17, productName: product.name };
      const harness = await edit(['StoreManager'], saved);
      const shell = harness.routeNativeElement!;
      http.expectOne((request) => request.url === products).flush(productPage([], 1, 5));
      await settle(harness);
      expect(shell.querySelector('.selected')?.textContent).toContain(product.name);
      expect(findButton(shell, 'Delete discount')).toBeUndefined();
      shell.querySelector<HTMLInputElement>('[formControlName=isActive]')!.click();
      await save(harness);
      http.expectOne({ method: 'GET', url: detail }).flush(saved);
      const put = http.expectOne({ method: 'PUT', url: detail });
      expect(json(put)).toEqual({
        name: fixture.name,
        description: fixture.description,
        type: 1,
        value: 25,
        productId: 17,
        categoryId: null,
        startDate: fixture.startDate + 'Z',
        endDate: fixture.endDate + 'Z',
        isActive: !isActive,
      });
      put.flush({ ...saved, isActive: !isActive });
      await settle(harness);
      expect(shell.textContent).toContain('Discount saved.');
      expect(shell.querySelector('app-promotion-badge')?.textContent?.trim()).toBe(
        isActive ? 'Disabled' : 'Active',
      );
    },
  );

  it('uses a fresh authoritative discount before editing and never overwrites changed fields silently', async () => {
    const harness = await edit();
    const shell = harness.routeNativeElement!;
    input(shell, 'name', 'Local edit');
    await save(harness);
    http.expectOne({ method: 'GET', url: detail }).flush({ ...fixture, value: 30 });
    await settle(harness);
    expect(shell.textContent).toContain('The saved discount changed while this editor was open.');
    expect(shell.querySelector<HTMLInputElement>('[formControlName=value]')?.value).toBe('30');
    expect(shell.querySelector<HTMLInputElement>('[formControlName=name]')?.value).toBe(
      fixture.name,
    );
    http.expectNone({ method: 'PUT', url: detail });
  });

  it('requires Admin confirmation to delete and re-reads the collection', async () => {
    const harness = await edit(['Admin']);
    const shell = harness.routeNativeElement!;
    button(shell, 'Delete discount').click();
    await settle(harness);
    const modal = shell.querySelector('dialog[open]')!;
    expect(modal.textContent).toContain(fixture.name);
    expect(document.activeElement).toBe(button(modal, 'Go back'));
    modal.dispatchEvent(new Event('cancel', { cancelable: true }));
    await settle(harness);
    expect(document.activeElement).toBe(button(shell, 'Delete discount'));
    http.expectNone((request) => request.method === 'DELETE');
    button(shell, 'Delete discount').click();
    await settle(harness);
    button(shell, 'Confirm deletion').click();
    http.expectOne({ method: 'GET', url: detail }).flush(fixture);
    const remove = http.expectOne({ method: 'DELETE', url: detail });
    expect(remove.request.body).toBeNull();
    remove.flush(null, { status: 204, statusText: 'No Content' });
    await settle(harness);
    http.expectOne({ method: 'GET', url: discounts }).flush([]);
    await settle(harness);
    expect(shell.textContent).toContain('No discounts have been created.');
  });

  it('refreshes a conflicted mutation and requires an explicit review', async () => {
    const harness = await edit();
    const shell = harness.routeNativeElement!;
    await save(harness);
    http.expectOne({ method: 'GET', url: detail }).flush(fixture);
    http
      .expectOne({ method: 'PUT', url: detail })
      .flush({ Message: 'Discount changed.' }, conflict);
    await settle(harness);
    expect(button(shell, 'Acknowledge update').disabled).toBe(true);
    http.expectOne({ method: 'GET', url: detail }).flush({ ...fixture, value: 42 });
    await settle(harness);
    expect(shell.querySelector<HTMLInputElement>('[formControlName=value]')?.value).toBe('42');
    button(shell, 'Acknowledge update').click();
    await settle(harness);
    expect(shell.querySelector('fieldset')?.disabled).toBe(false);
    http.expectNone({ method: 'PUT', url: detail });
  });

  it('reconciles ambiguous creation against the authoritative list without replaying the POST', async () => {
    const harness = await open(screen + '/new');
    const shell = fill(harness);
    await save(harness);
    http.expectOne({ method: 'POST', url: discounts }).error(new ProgressEvent('error'));
    await settle(harness);
    expect(shell.textContent).toContain('The discount may have been created.');
    expect(button(shell, 'Return to draft').disabled).toBe(true);
    http
      .expectOne({ method: 'GET', url: discounts })
      .flush([{ ...fixture, id: 23, name: 'Winter fixture' }]);
    await settle(harness);
    expect(shell.querySelector('a[href="/staff/discounts/23/edit"]')?.textContent).toContain(
      'Winter fixture',
    );
    expect(button(shell, 'Return to draft').disabled).toBe(false);
    expect(shell.querySelector('fieldset')?.disabled).toBe(true);
    http.expectNone({ method: 'POST', url: discounts });
  });

  it('refreshes an ambiguous existing write and keeps mutation controls blocked until review', async () => {
    const harness = await edit(['Admin']);
    const shell = harness.routeNativeElement!;
    shell.querySelector<HTMLInputElement>('[formControlName=isActive]')!.click();
    await save(harness);
    http.expectOne({ method: 'GET', url: detail }).flush(fixture);
    http.expectOne({ method: 'PUT', url: detail }).error(new ProgressEvent('error'));
    await settle(harness);
    expect(shell.textContent).toContain('The operation may have succeeded.');
    expect(button(shell, 'Acknowledge update').disabled).toBe(true);
    http.expectOne({ method: 'GET', url: detail }).flush({ ...fixture, isActive: false });
    await settle(harness);
    expect(shell.querySelector('app-promotion-badge')?.textContent?.trim()).toBe('Disabled');
    expect(shell.querySelector('fieldset')?.disabled).toBe(true);
    expect(button(shell, 'Acknowledge update').disabled).toBe(false);
    http.expectNone((request) => request.method !== 'GET');
  });

  it('handles invalid or missing IDs and discards stale detail responses on account switch', async () => {
    const harness = await open(screen + '/0/edit');
    expect(harness.routeNativeElement?.textContent).toContain('Invalid discount ID.');
    http.expectNone((request) => request.url.startsWith(discounts));
    await harness.navigateByUrl(screen + '/11/edit');
    const previous = http.expectOne(detail);
    TestBed.inject(AuthService)
      .login({ email: 'next@example.test', password: 'FixturePassword1' })
      .subscribe();
    http
      .expectOne(api + '/auth/login')
      .flush({ ...authFixture(['Admin'], 'next.fixture.session'), userId: 18 });
    await settle(harness);
    expect(previous.cancelled).toBe(true);
    const next = http.expectOne(detail);
    expect(next.request.headers.get('Authorization')).toBe('Bearer next.fixture.session');
    next.flush(null, notFound);
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('Discount not found.');
  });

  it('refreshes cached cart and wishlist prices on return to the storefront for a dual-role operator', async () => {
    const harness = await open('/cart', ['Customer', 'Admin']);
    http.expectOne(categories).flush([]);
    flushShopping(http, cartResponse());
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('498.00');
    await harness.navigateByUrl(screen);
    await settle(harness);
    http.expectOne(discounts).flush([fixture]);
    await harness.navigateByUrl('/cart');
    await settle(harness);
    http.expectOne(categories).flush([]);
    flushShopping(http, cartResponse({ totalPrice: 598, discountAmount: 0 }));
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('598.00');
  });
});
