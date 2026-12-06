import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../environments/environment';
import { routes } from '../../app.routes';
import { authFixture } from '../../core/auth/auth.fixtures';
import { SESSION_KEY } from '../../core/auth/auth-session';
import { AuthService } from '../../core/auth/auth.service';
import { jwtInterceptor } from '../../core/auth/jwt.interceptor';
import { PagedResult } from '../../shared/models/paged-result';
import { AddressDto } from '../addresses/address.models';
import { AddressesApi } from '../addresses/addresses-api';
import {
  CheckoutPreview,
  CreateOrderDto,
  OrderDto,
  OrderStatus,
  OrderSummaryDto,
  PaymentMethod,
  PaymentStatus,
} from '../orders/order.models';
import { CartStore } from '../shopping/cart/cart-store';
import {
  cartResponse,
  cartUrl,
  emptyCart,
  flushShopping,
  wishlistItem,
  wishlistUrl,
} from '../shopping/shopping.fixtures';

const api = environment.apiBaseUrl;
const addressesUrl = api + '/addresses';
const ordersUrl = api + '/orders';
const previewUrl = ordersUrl + '/checkout-preview';
const recoveryKey = 'nexora.checkout.' + api + '.4';
const confirmationToken = 'v1.' + 'a'.repeat(96);
const myOrders = ordersUrl + '/my';
const defaultAddress: AddressDto = {
  id: 3,
  recipientName: 'Fixture Recipient',
  phoneNumber: '+995 555 01 02 03',
  addressLine: 'Default fixture address',
  city: 'Tbilisi',
  postalCode: '0101',
  country: 'Georgia',
  isDefault: true,
  createdAt: '2026-11-10T10:00:00Z',
};
const extraAddress: AddressDto = {
  ...defaultAddress,
  id: 4,
  addressLine: 'Other fixture address',
  isDefault: false,
};
const orderFixture: OrderDto = {
  id: 31,
  userId: 4,
  createdAt: '2026-12-01T14:37:01Z',
  updatedAt: null,
  status: OrderStatus.Pending,
  paymentStatus: PaymentStatus.Pending,
  paymentMethod: PaymentMethod.CashOnDelivery,
  shippingAddress: { ...defaultAddress, addressLine: 'Historical fixture address' },
  subtotal: 598,
  discountAmount: 100,
  shippingCost: 0,
  taxAmount: 0,
  totalAmount: 498,
  items: [
    {
      id: 5,
      productId: 17,
      productName: 'Historical headphones',
      quantity: 2,
      unitPrice: 299,
      totalPrice: 598,
      discountName: 'Historical offer',
      discountAmount: 100,
      finalTotalPrice: 498,
    },
  ],
};
const wishlist = { id: 7, items: [wishlistItem()], totalItems: 1 };
const noContent = { status: 204, statusText: 'No Content' };

function orderPage(
  items: readonly OrderSummaryDto[],
  pageNumber = 1,
  totalCount = items.length,
): PagedResult<OrderSummaryDto> {
  const totalPages = Math.ceil(totalCount / 10);
  return {
    items,
    pageNumber,
    pageSize: 10,
    totalPages,
    totalCount,
    hasPreviousPage: pageNumber > 1,
    hasNextPage: pageNumber < totalPages,
  };
}

describe('Customer checkout and orders', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.removeItem(SESSION_KEY);
    sessionStorage.removeItem(recoveryKey);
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
      sessionStorage.removeItem(recoveryKey);
    }
  });

  async function settle(harness: RouterTestingHarness): Promise<void> {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function open(path = '/checkout', roles: readonly string[] = ['Customer']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    http.expectOne(api + '/categories').flush([]);
    await settle(harness);
    return harness;
  }

  async function checkout(cart = cartResponse(), addresses = [extraAddress, defaultAddress]) {
    const harness = await open();
    flushShopping(http, cart, wishlist);
    await settle(harness);
    http.expectOne({ method: 'GET', url: addressesUrl }).flush(addresses);
    await settle(harness);
    const selected = addresses.find((address) => address.isDefault) ?? addresses[0];
    if (selected && cart.canCheckout) {
      flushPreview(selected, cart);
      await settle(harness);
    }
    return harness;
  }

  function flushPreview(address = defaultAddress, cart = cartResponse(), token = confirmationToken) {
    const request = http.expectOne({ method: 'POST', url: previewUrl });
    expect(request.request.body).toEqual({ addressId: address.id, paymentMethod: 1 });
    request.flush({
      confirmationToken: token,
      expiresAt: '2030-01-01T00:00:00Z',
      purchase: {
        addressId: address.id, shippingAddress: address,
        paymentMethod: 1, currency: 'GEL',
        items: cart.items.map((item) => ({ ...item, discountId: 5 })),
        subtotal: cart.subtotal, discountAmount: cart.discountAmount,
        shippingCost: 0, taxAmount: 0, totalAmount: cart.totalPrice,
      },
    } satisfies CheckoutPreview);
  }

  function findButton(shell: HTMLElement, label: string) {
    const control = [...shell.querySelectorAll<HTMLButtonElement>('button')].find((button) =>
      button.textContent?.trim().startsWith(label),
    );
    expect(control, label).toBeDefined();
    return control!;
  }

  function setAddressField(shell: HTMLElement, field: string, value: string): void {
    const control = shell.querySelector<HTMLInputElement>('#shipping-' + field)!;
    control.value = value;
    control.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function fillAddressForm(shell: HTMLElement): void {
    for (const field of [
      'recipientName',
      'phoneNumber',
      'addressLine',
      'city',
      'postalCode',
      'country',
    ] as const) {
      setAddressField(shell, field, defaultAddress[field]);
    }
  }

  function postOrder() {
    return http.expectOne({ method: 'POST', url: ordersUrl });
  }

  it.each(['/checkout', '/orders', '/orders/31', '/orders/31/confirmation'])(
    'preserves the guest return destination for %s',
    async (path) => {
      const harness = await open(path, []);
      const router = TestBed.inject(Router);
      expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(path);
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
      http.expectNone(
        (request) => request.url.startsWith(ordersUrl) || request.url.startsWith(addressesUrl),
      );
    },
  );

  it.each(['Admin', 'StoreManager'])(
    'keeps checkout and order requests away from %s',
    async (role) => {
      const harness = await open('/checkout', [role]);
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
      await harness.navigateByUrl('/orders/31/confirmation');
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
      http.expectNone(
        (request) => request.url.startsWith(ordersUrl) || request.url.startsWith(addressesUrl),
      );
    },
  );

  it.each([
    { cart: emptyCart, message: 'Your cart is empty.' },
    { cart: cartResponse({ canCheckout: false }), message: 'Some items are unavailable.' },
    {
      cart: cartResponse({ canCheckout: false, checkoutLimitMessage: 'A cart can contain up to 1,000 units.' }),
      message: 'A cart can contain up to 1,000 units.',
    },
  ])(
    'refreshes a previously loaded cart and blocks checkout when $message',
    async ({ cart, message }) => {
      const harness = await open('/cart');
      flushShopping(http, cartResponse());
      await settle(harness);
      expect(harness.routeNativeElement?.querySelector('a[href="/checkout"]')).not.toBeNull();
      await harness.navigateByUrl('/checkout');
      http.expectOne({ method: 'GET', url: cartUrl }).flush(cart);
      await settle(harness);
      expect(harness.routeNativeElement?.textContent).toContain(message);
      http.expectNone(addressesUrl);
      http.expectNone({ method: 'POST', url: ordersUrl });
    },
  );

  it('selects the backend default and submits a different chosen address and the reviewed GEL total once', async () => {
    const harness = await checkout();
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Cash on delivery');
    expect(shell.textContent).toContain('Additional tax');
    expect(shell.textContent).toContain('Default fixture address');
    expect(shell.querySelector<HTMLInputElement>('input[value="3"]')?.checked).toBe(true);
    shell.querySelector<HTMLInputElement>('input[value="4"]')!.click();
    await settle(harness);
    http.expectNone(ordersUrl);
    flushPreview(extraAddress);
    await settle(harness);
    const place = findButton(shell, 'Place order');
    place.click();
    place.click();
    TestBed.inject(CartStore).add(17, 1);
    http.expectNone({ method: 'POST', url: cartUrl + '/items' });
    const write = postOrder();
    expect(write.request.body).toEqual({
      addressId: 4,
      paymentMethod: 1,
      expectedTotalAmount: 498,
      confirmationToken,
      idempotencyKey: expect.stringMatching(/^[0-9a-f-]{36}$/i),
    });
    await settle(harness);
    expect(shell.textContent).toContain('Checking your purchase');
    write.flush(orderFixture, { status: 201, statusText: 'Created' });
    http.expectOne({ method: 'GET', url: cartUrl }).flush(emptyCart);
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe('/orders/31/confirmation');
    expect(shell.textContent).toContain('Your order has been placed');
    expect(shell.textContent).toContain('Historical fixture address');
    expect(shell.querySelector('.facts div:last-child dd')?.textContent).toBe('Pending');
    expect(shell.querySelector('a[aria-label="Cart, 0 items"]')).not.toBeNull();
    expect(shell.querySelector('a[aria-label="Wishlist, 1 saved"]')).not.toBeNull();
    http.expectNone(myOrders + '/31');
    http.expectNone(wishlistUrl);
  });

  it('validates a new address, sends a typed request, and selects the returned address', async () => {
    const harness = await checkout(cartResponse(), []);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.place-order')).toBeNull();
    findButton(shell, 'Add address').click();
    harness.detectChanges();
    findButton(shell, 'Save address').click();
    harness.detectChanges();
    expect(shell.querySelector('#shipping-recipientName-error')?.textContent).toContain(
      'Enter this field',
    );
    fillAddressForm(shell);
    setAddressField(shell, 'phoneNumber', 'invalid phone');
    findButton(shell, 'Save address').click();
    harness.detectChanges();
    expect(shell.querySelector('#shipping-phoneNumber-error')?.textContent).toContain(
      'valid phone',
    );
    http.expectNone({ method: 'POST', url: addressesUrl });
    setAddressField(shell, 'phoneNumber', defaultAddress.phoneNumber);
    const save = findButton(shell, 'Save address');
    save.click();
    save.click();
    const request = http.expectOne({ method: 'POST', url: addressesUrl });
    const { id, createdAt, isDefault, ...fields } = defaultAddress;
    expect(request.request.body).toEqual({ ...fields, isDefault: false });
    request.flush(defaultAddress, { status: 201, statusText: 'Created' });
    await settle(harness);
    flushPreview();
    await settle(harness);
    expect(shell.querySelector('app-address-form')).toBeNull();
    expect(shell.querySelector<HTMLInputElement>('input[value="3"]')?.checked).toBe(true);
    expect(findButton(shell, 'Place order').disabled).toBe(false);
  });

  it('updates a saved address with the actual fields and surfaces ASP.NET validation', async () => {
    const harness = await checkout(cartResponse(), [defaultAddress]);
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Edit address').click();
    harness.detectChanges();
    expect(shell.querySelector<HTMLInputElement>('#shipping-recipientName')?.value).toBe(
      defaultAddress.recipientName,
    );
    setAddressField(shell, 'postalCode', '0102');
    findButton(shell, 'Save address').click();
    const update = http.expectOne({ method: 'PUT', url: addressesUrl + '/3' });
    expect(update.request.body).not.toHaveProperty('isDefault');
    expect(update.request.body).toMatchObject({ postalCode: '0102' });
    update.flush(
      { title: 'Validation failed', errors: { PostalCode: ['Check the postal code.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle(harness);
    expect(shell.querySelector('#shipping-postalCode-error')?.textContent).toContain(
      'Check the postal code.',
    );
    setAddressField(shell, 'postalCode', '0103');
    findButton(shell, 'Save address').click();
    http
      .expectOne({ method: 'PUT', url: addressesUrl + '/3' })
      .flush({ ...defaultAddress, postalCode: '0103' });
    await settle(harness);
    flushPreview({ ...defaultAddress, postalCode: '0103' });
    await settle(harness);
    expect(shell.textContent).toContain('0103');
  });

  it('refreshes saved addresses after a conflict without replaying the edit', async () => {
    const harness = await checkout(cartResponse(), [defaultAddress]);
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Edit address').click();
    harness.detectChanges();
    setAddressField(shell, 'postalCode', '0103');
    findButton(shell, 'Save address').click();
    const update = http.expectOne({ method: 'PUT', url: addressesUrl + '/3' });
    update.flush(
      { Message: 'Address update is busy. Refresh and try again.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle(harness);
    expect(shell.querySelector<HTMLFieldSetElement>('app-address-form fieldset')?.disabled).toBe(true);
    http
      .expectOne({ method: 'GET', url: addressesUrl })
      .flush([{ ...defaultAddress, postalCode: '0104' }]);
    await settle(harness);
    expect(shell.textContent).toContain('0104');
    expect(shell.textContent).toContain('Address update is busy.');
    expect(shell.querySelector<HTMLInputElement>('#shipping-postalCode')?.value).toBe('0103');
    expect(findButton(shell, 'Save address').matches(':disabled')).toBe(false);
    http.expectNone({ method: 'PUT', url: addressesUrl + '/3' });
  });

  it('matches the address read, set-default and delete contracts', async () => {
    const harness = await checkout();
    const service = TestBed.inject(AddressesApi);
    await settle(harness);
    let address: AddressDto | undefined;
    service.get(3).subscribe((dto) => (address = dto));
    http.expectOne({ method: 'GET', url: addressesUrl + '/3' }).flush(defaultAddress);
    expect(address?.id).toBe(3);
    service.setDefault(4).subscribe();
    const request = http.expectOne({ method: 'PUT', url: addressesUrl + '/4/default' });
    expect(request.request.body).toBeNull();
    request.flush(null, noContent);
    service.remove(3).subscribe();
    http.expectOne({ method: 'DELETE', url: addressesUrl + '/3' }).flush(null, noContent);
  });

  it.each(['checkout_confirmation_required', 'checkout_confirmation_expired'])(
    'requires a newly reviewed preview and another submission after %s', async (code) => {
    const harness = await checkout();
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Place order').click();
    const initial = postOrder();
    const originalKey = initial.request.body.idempotencyKey;
    initial.flush(
      { Message: 'Review a new preview.', Code: code },
      { status: 409, statusText: 'Conflict' },
    );
    http
      .expectOne({ method: 'GET', url: cartUrl })
      .flush(cartResponse({ totalPrice: 598, discountAmount: 0 }));
    await settle(harness);
    const updatedToken = 'v1.' + 'b'.repeat(96);
    flushPreview(defaultAddress, cartResponse({ totalPrice: 598, discountAmount: 0 }), updatedToken);
    await settle(harness);
    expect(shell.textContent).toContain('Review the updated details');
    expect(findButton(shell, 'Place order').disabled).toBe(true);
    http.expectNone({ method: 'POST', url: ordersUrl });
    findButton(shell, 'Confirm purchase details').click();
    harness.detectChanges();
    expect(findButton(shell, 'Place order').disabled).toBe(false);
    http.expectNone({ method: 'POST', url: ordersUrl });
    findButton(shell, 'Place order').click();
    const retried = postOrder();
    expect(retried.request.body.expectedTotalAmount).toBe(598);
    expect(retried.request.body.confirmationToken).toBe(updatedToken);
    expect(retried.request.body.idempotencyKey).not.toBe(originalKey);
    retried.flush({ Message: 'Insufficient stock.' }, { status: 409, statusText: 'Conflict' });
    http.expectOne({ method: 'GET', url: cartUrl }).flush(cartResponse({ canCheckout: false }));
    await settle(harness);
    expect(shell.textContent).toContain('Insufficient stock');
    expect(shell.textContent).toContain('Some items are unavailable');
  });

  it('sends an explicit zero value and invalidates a deleted shipping address', async () => {
    const harness = await checkout(cartResponse({ totalPrice: 0 }));
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Place order').click();
    const request = postOrder();
    expect(request.request.body.expectedTotalAmount).toBe(0);
    request.flush(
      { Message: 'Shipping address not found.' },
      { status: 404, statusText: 'Not Found' },
    );
    http.expectOne({ method: 'GET', url: cartUrl }).flush(cartResponse({ totalPrice: 0 }));
    await settle(harness);
    http.expectOne({ method: 'GET', url: addressesUrl }).flush([]);
    await settle(harness);
    expect(shell.textContent).toContain('Shipping address not found');
    expect(shell.querySelector('.place-order')).toBeNull();
  });

  it.each(['network failure', 'invalid success body'])(
    'recovers an ambiguous checkout after %s with the same request and an empty cart', async (failure) => {
    const harness = await checkout();
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Place order').click();
    const initial = postOrder();
    const original = initial.request.body;
    if (failure === 'network failure') initial.error(new ProgressEvent('error'));
    else initial.flush(null, { status: 201, statusText: 'Created' });
    http.expectOne({ method: 'GET', url: cartUrl }).flush(emptyCart);
    await settle(harness);
    expect(shell.textContent).toContain('This order may already exist');
    expect(shell.querySelector('.notice a[href="/orders"]')?.textContent).toContain(
      'Check order history',
    );
    expect(shell.querySelector('.place-order')).toBeNull();
    http.expectNone({ method: 'POST', url: ordersUrl });
    findButton(shell, 'Recover order').click();
    const replay = postOrder();
    expect(replay.request.body).toEqual(original);
    replay.flush(orderFixture, { status: 201, statusText: 'Created' });
    http.expectOne({ method: 'GET', url: cartUrl }).flush(emptyCart);
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe('/orders/31/confirmation');
    expect(sessionStorage.getItem(recoveryKey)).toBeNull();
  });

  it('cancels a preview for an obsolete address selection and waits for the newer preview', async () => {
    const harness = await checkout();
    const shell = harness.routeNativeElement!;
    shell.querySelector<HTMLInputElement>('input[value="4"]')!.click();
    await settle(harness);
    const obsolete = http.expectOne(previewUrl);
    expect(obsolete.request.body.addressId).toBe(4);
    shell.querySelector<HTMLInputElement>('input[value="3"]')!.click();
    await settle(harness);
    expect(obsolete.cancelled).toBe(true);
    expect(shell.querySelector('.place-order')).toBeNull();
    flushPreview();
    await settle(harness);
    expect(findButton(shell, 'Place order').disabled).toBe(false);
  });

  it('restores an unresolved attempt after reload and hides it after switching customers', async () => {
    const request: CreateOrderDto = {
      idempotencyKey: '1f442c05-e525-4d3f-a942-780a586c3021', confirmationToken,
      addressId: 3, paymentMethod: PaymentMethod.CashOnDelivery, expectedTotalAmount: 498,
    };
    sessionStorage.setItem(recoveryKey, JSON.stringify(request));
    const harness = await open();
    flushShopping(http, emptyCart);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(findButton(shell, 'Recover order').disabled).toBe(false);
    http.expectNone(previewUrl);
    findButton(shell, 'Recover order').click();
    const pending = postOrder();
    expect(pending.request.body).toEqual(request);
    TestBed.inject(AuthService).login({ email: 'different@example.test', password: 'FixturePassword1' }).subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(), userId: 5 });
    await settle(harness);
    expect(pending.cancelled).toBe(true);
    flushShopping(http, emptyCart);
    await settle(harness);
    expect(shell.textContent).not.toContain('Recover order');
  });

  it('allows sign-in navigation when checkout expires during submission', async () => {
    const harness = await checkout();
    findButton(harness.routeNativeElement!, 'Place order').click();
    postOrder().flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fcheckout');
    expect(TestBed.inject(CartStore).cart()).toBeNull();
    http.expectNone({ method: 'GET', url: cartUrl });
  });

  it('cancels a pending address write and clears the previous selection when the account changes', async () => {
    const harness = await checkout(cartResponse(), [defaultAddress]);
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Add address').click();
    harness.detectChanges();
    fillAddressForm(shell);
    findButton(shell, 'Save address').click();
    const stale = http.expectOne({ method: 'POST', url: addressesUrl });
    TestBed.inject(AuthService)
      .login({ email: 'different@example.test', password: 'FixturePassword1' })
      .subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(), userId: 5 });
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    expect(shell.textContent).not.toContain('Default fixture address');
    expect(shell.querySelector('app-address-form')).toBeNull();
    flushShopping(http, cartResponse());
    await settle(harness);
    http.expectOne(addressesUrl).flush([{ ...extraAddress, isDefault: true }]);
    await settle(harness);
    flushPreview(extraAddress);
    await settle(harness);
    expect(shell.textContent).toContain('Other fixture address');
    expect(shell.querySelector<HTMLInputElement>('input[value="4"]')?.checked).toBe(true);
  });

  it('supports confirmation refresh with historical prices and shipping data', async () => {
    const harness = await open('/orders/31/confirmation');
    flushShopping(http);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Loading order');
    http.expectOne({ method: 'GET', url: myOrders + '/31' }).flush({
      ...orderFixture,
      createdAt: '2026-12-01T14:37:01',
    });
    await settle(harness);
    expect(shell.textContent).toContain('Order #31');
    expect(shell.querySelector('time')?.getAttribute('datetime')).toBe(orderFixture.createdAt);
    expect(shell.textContent).toContain('Historical fixture address');
    expect(shell.textContent).toContain('Historical offer');
    expect(shell.textContent).toContain('299.00');
    expect(shell.textContent).toContain('498.00');
    expect(shell.querySelector('.progress [aria-current="step"]')?.textContent).toContain(
      'Pending',
    );
    expect(shell.querySelector('a[href="/orders/31"]')?.textContent).toContain(
      'View order details',
    );
    http.expectNone(addressesUrl);
    http.expectNone(api + '/products/17');
  });

  it('uses backend pagination and retries a failed history read', async () => {
    const harness = await open('/orders');
    flushShopping(http);
    const shell = harness.routeNativeElement!;
    function page(number: number) {
      return http.expectOne(
        (request) =>
          request.url === myOrders &&
          request.params.get('pageNumber') === String(number) &&
          request.params.get('pageSize') === '10',
      );
    }
    page(1).flush({ Message: 'Try later.' }, { status: 500, statusText: 'Server Error' });
    await settle(harness);
    expect(shell.textContent).toContain('Order history could not be loaded');
    findButton(shell, 'Try again').click();
    await settle(harness);
    page(1).flush(orderPage([{ ...orderFixture, totalItems: 2 }], 1, 11));
    await settle(harness);
    expect(shell.textContent).toContain('Page 1 of 2');
    expect(shell.querySelector('.order-card dl div:nth-child(4) dd')?.textContent).toBe('2');
    await harness.navigateByUrl('/orders?page=2');
    await settle(harness);
    page(2).flush(orderPage([{ ...orderFixture, id: 12, totalItems: 4 }], 2, 11));
    await settle(harness);
    expect(shell.textContent).toContain('Order #12');
    expect(shell.textContent).not.toContain('Order #31');
    expect(shell.textContent).toContain('Page 2 of 2');
  });

  it('shows empty history and handles a missing order without exposing unrelated data', async () => {
    const harness = await open('/orders');
    flushShopping(http);
    http.expectOne((request) => request.url === myOrders).flush(orderPage([]));
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('placed an order yet');
    await harness.navigateByUrl('/orders/31');
    http
      .expectOne(myOrders + '/31')
      .flush({ Message: 'Order not found.' }, { status: 404, statusText: 'Not Found' });
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('Order not found');
    expect(harness.routeNativeElement?.querySelector('app-address-text')).toBeNull();
  });

  it('cancels eligible orders only after confirmation and uses the returned Cancelled status', async () => {
    const harness = await open('/orders/31');
    flushShopping(http);
    http.expectOne(myOrders + '/31').flush({ ...orderFixture, status: OrderStatus.Confirmed });
    await settle(harness);
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Cancel order').click();
    harness.detectChanges();
    findButton(shell, 'Keep order').click();
    harness.detectChanges();
    http.expectNone({ method: 'PUT', url: myOrders + '/31/cancel' });
    findButton(shell, 'Cancel order').click();
    harness.detectChanges();
    const confirm = findButton(shell, 'Confirm cancellation');
    confirm.click();
    confirm.click();
    const cancel = http.expectOne({ method: 'PUT', url: myOrders + '/31/cancel' });
    expect(cancel.request.body).toBeNull();
    cancel.flush({ ...orderFixture, status: OrderStatus.Cancelled });
    await settle(harness);
    expect(shell.textContent).toContain('Order cancelled.');
    expect(shell.querySelector('.progress')).toBeNull();
    http.expectNone(cartUrl);
  });

  it('refreshes cancellation conflicts and links delivered items to the existing review route', async () => {
    const harness = await open('/orders/31');
    flushShopping(http);
    http.expectOne(myOrders + '/31').flush(orderFixture);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    findButton(shell, 'Cancel order').click();
    harness.detectChanges();
    findButton(shell, 'Confirm cancellation').click();
    http
      .expectOne(myOrders + '/31/cancel')
      .flush({ Message: 'Order status changed.' }, { status: 409, statusText: 'Conflict' });
    await settle(harness);
    http
      .expectOne(myOrders + '/31')
      .flush({ ...orderFixture, status: OrderStatus.Delivered, paymentStatus: PaymentStatus.Paid });
    await settle(harness);
    expect(shell.textContent).toContain('Order status changed');
    expect(shell.textContent).not.toContain('Cancel order');
    expect(shell.querySelector('.progress [aria-current="step"]')?.textContent).toContain(
      'Delivered',
    );
    expect(shell.querySelector('.lines a')?.getAttribute('href')).toBe(
      '/products/17#product-reviews',
    );
  });

  it('withholds cancellation for paid or refunded orders even before shipment', async () => {
    const harness = await open('/orders/31');
    flushShopping(http);
    http.expectOne(myOrders + '/31').flush({ ...orderFixture, paymentStatus: PaymentStatus.Paid });
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).not.toContain('Cancel order');
    await harness.navigateByUrl('/orders/32');
    await settle(harness);
    http
      .expectOne(myOrders + '/32')
      .flush({ ...orderFixture, id: 32, paymentStatus: PaymentStatus.Refunded });
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).not.toContain('Cancel order');
  });

  it('cancels stale order loads and hides the previous customer snapshot immediately', async () => {
    const harness = await open('/orders/31');
    flushShopping(http);
    const stale = http.expectOne(myOrders + '/31');
    await harness.navigateByUrl('/orders/32');
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    http.expectOne(myOrders + '/32').flush({ ...orderFixture, id: 32 });
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Historical fixture address');
    TestBed.inject(AuthService)
      .login({ email: 'different@example.test', password: 'FixturePassword1' })
      .subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(), userId: 5 });
    harness.detectChanges();
    expect(shell.textContent).not.toContain('Historical fixture address');
    await settle(harness);
    flushShopping(http);
    http.expectOne(myOrders + '/32').flush(null, { status: 404, statusText: 'Not Found' });
    await settle(harness);
    expect(shell.textContent).toContain('Order not found');
  });
});
