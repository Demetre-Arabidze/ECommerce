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
import { productFixture, productPage } from '../catalog/product.fixtures';
import { CartStore } from './cart/cart-store';
import {
  cartLine,
  cartResponse,
  cartUrl,
  emptyCart,
  emptyWishlist,
  flushShopping,
  wishlistItem,
  wishlistUrl,
} from './shopping.fixtures';
import { WishlistApi } from './wishlist/wishlist-api';
import { WishlistStore } from './wishlist/wishlist-store';

const api = environment.apiBaseUrl;
const catalogUrl = api + '/products';
const saved = { id: 55, items: [wishlistItem()], totalItems: 1 };
const noContent = { status: 204, statusText: 'No Content' };

describe('Shopping cart and wishlist', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.removeItem(SESSION_KEY);
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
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
      vi.restoreAllMocks();
    }
  });

  async function settle(harness: RouterTestingHarness): Promise<void> {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function open(path: string, roles: readonly string[] = ['Customer']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    http.expectOne(api + '/categories').flush([]);
    await settle(harness);
    return harness;
  }

  function button(shell: HTMLElement, label: string): HTMLButtonElement {
    const match = [...shell.querySelectorAll<HTMLButtonElement>('button')].find(
      (item) => (item.getAttribute('aria-label') ?? item.textContent?.trim()) === label,
    );
    expect(match, label).toBeDefined();
    return match!;
  }

  function setInput(input: HTMLInputElement, value: string): void {
    input.value = value;
    input.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function fillCatalog() {
    http
      .expectOne((request) => request.url === catalogUrl)
      .flush(
        productPage([
          productFixture({ name: 'Test headphones', stock: 4 }),
          productFixture({ id: 18, name: 'Test speaker' }),
        ]),
      );
  }

  function fillDetails() {
    http.expectOne(catalogUrl + '/17').flush(productFixture({ name: 'Test headphones', stock: 4 }));
  }

  function fillDetailsSections() {
    const url = catalogUrl + '/17';
    http.expectOne(url + '/images').flush([]);
    http.expectOne(url + '/specifications').flush([]);
    http.expectOne((request) => request.url === url + '/reviews').flush(productPage());
    http.expectOne(url + '/reviews/summary').flush({
      averageRating: 0,
      totalReviews: 0,
      oneStarCount: 0,
      twoStarCount: 0,
      threeStarCount: 0,
      fourStarCount: 0,
      fiveStarCount: 0,
    });
    const own = http.match(url + '/reviews/my');
    if (own.length) {
      own[0].flush(null, noContent);
      http.expectOne(url + '/reviews/can-review').flush({ canReview: false });
    }
  }

  function expectCartBadge(shell: HTMLElement, count: number) {
    expect(shell.querySelector('a[aria-label="Cart, ' + count + ' items"]')?.textContent).toContain(
      String(count),
    );
  }

  it('loads each collection once and uses backend prices, totals, quantity and eligibility', async () => {
    const harness = await open('/cart');
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Loading your cart');
    flushShopping(
      http,
      cartResponse({ subtotal: 618, discountAmount: 110, totalPrice: 508 }),
      saved,
    );
    await settle(harness);
    const line = shell.querySelector('.line')!;
    expect(line.textContent).toContain('299.00');
    expect(line.textContent).toContain('249.00');
    expect(line.textContent).toContain('Audio offer');
    expect(line.textContent).toContain('598.00');
    expect(line.textContent).toContain('498.00');
    expect(line.querySelector('h3 a')?.getAttribute('href')).toBe('/products/17');
    expect(shell.querySelector('.summary')?.textContent).toContain('618.00');
    expect(shell.querySelector('.summary')?.textContent).toContain('110.00');
    expect(shell.querySelector('.summary')?.textContent).toContain('508.00');
    expect(shell.querySelector('.checkout-blocked')).toBeNull();
    expect(shell.querySelector('.summary a[href="/checkout"]')?.textContent).toContain(
      'Proceed to checkout',
    );
    expectCartBadge(shell, 2);
    expect(shell.querySelector('[aria-label="Wishlist, 1 saved"]')?.textContent).toContain('1');
    await harness.navigateByUrl('/wishlist');
    expect(shell.textContent).toContain('Nexora test brand');
    http.expectNone(
      (request) => request.url.startsWith(cartUrl) || request.url.startsWith(wishlistUrl),
    );
  });

  it('adds from a catalog card and shares wishlist membership without per-card requests', async () => {
    const harness = await open('/products');
    fillCatalog();
    flushShopping(http, emptyCart, saved);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const add = button(shell, 'Add to cart: Test headphones');
    expect(button(shell, 'Save to wishlist: Test headphones').getAttribute('aria-pressed')).toBe(
      'true',
    );
    expect(button(shell, 'Add to cart: Test speaker').disabled).toBe(true);
    add.click();
    add.click();
    const request = http.expectOne({ method: 'POST', url: cartUrl + '/items' });
    expect(request.request.body).toEqual({ productId: 17, quantity: 1 });
    harness.detectChanges();
    expect(add.disabled).toBe(true);
    expect(shell.textContent).not.toContain('Added to your cart.');
    request.flush(cartResponse());
    await settle(harness);
    expectCartBadge(shell, 2);
    expect(shell.querySelector('.feedback[role=status]')?.textContent).toContain(
      'Added to your cart.',
    );
    http.expectNone((req) => req.url.startsWith(wishlistUrl + '/'));
  });

  it('validates product detail quantities against stock remaining after the existing cart quantity', async () => {
    const harness = await open('/products/17');
    flushShopping(http, cartResponse());
    fillDetails();
    await settle(harness);
    fillDetailsSections();
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const quantity = shell.querySelector<HTMLInputElement>('app-product-shopping-actions input')!;
    expect(quantity.getAttribute('max')).toBe('2');
    const add = button(shell, 'Add to cart: Test headphones');
    for (const value of ['0', '1.5', '3', '']) {
      setInput(quantity, value);
      harness.detectChanges();
      expect(add.disabled).toBe(true);
      add.click();
      http.expectNone(cartUrl + '/items');
    }
    setInput(quantity, '2');
    harness.detectChanges();
    add.click();
    const request = http.expectOne({ method: 'POST', url: cartUrl + '/items' });
    expect(request.request.body).toEqual({ productId: 17, quantity: 2 });
    request.flush(cartResponse({ totalItems: 4, items: [cartLine({ quantity: 4 })] }));
    await settle(harness);
    expectCartBadge(shell, 4);
    expect(add.disabled).toBe(true);
    expect(shell.textContent).toContain('All available stock is already in your cart');
  });

  it('limits quantity increases to the remaining capacity of the cart', async () => {
    const harness = await open('/cart');
    const first = cartLine({ quantity: 98, availableStock: 200 });
    const otherLines = Array.from({ length: 10 }, (_, index) =>
      cartLine({ id: 90 + index, productId: 30 + index, availableStock: 200, quantity: index === 9 ? 1 : 100 }),
    );
    flushShopping(http, cartResponse({ totalItems: 999, items: [first, ...otherLines] }));
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const line = shell.querySelector<HTMLElement>('app-cart-line')!;
    const quantity = line.querySelector<HTMLInputElement>('input')!;
    expect(quantity.max).toBe('99');
    setInput(quantity, '100');
    harness.detectChanges();
    expect(button(line, 'Update').disabled).toBe(true);
    http.expectNone(cartUrl + '/items/77');
    setInput(quantity, '99');
    harness.detectChanges();
    button(line, 'Update').click();
    const request = http.expectOne({ method: 'PUT', url: cartUrl + '/items/77' });
    expect(request.request.body).toEqual({ quantity: 99 });
    request.flush(cartResponse({
      totalItems: 1000, items: [{ ...first, quantity: 99 }, ...otherLines],
    }));
    await settle(harness);
    expect(button(line, 'Increase quantity for Test headphones').disabled).toBe(true);
  });

  it('shows a legacy cart limit and lets the customer reduce an oversized line', async () => {
    const harness = await open('/cart');
    const huge = 2_147_483_647;
    const first = cartLine({ quantity: huge, availableStock: huge });
    const other = cartLine({ id: 78, productId: 18, quantity: 1 });
    const message = 'Each cart product must have between 1 and 100 units.';
    flushShopping(http, cartResponse({
      totalItems: huge + 1, items: [first, other], checkoutLimitMessage: message, canCheckout: false,
    }));
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const line = shell.querySelector<HTMLElement>('app-cart-line')!;
    const quantity = line.querySelector<HTMLInputElement>('input')!;
    expect(shell.textContent).toContain(message);
    expect(shell.querySelector('a[href="/checkout"]')).toBeNull();
    expect(quantity.value).toBe(String(huge));
    expect(quantity.max).toBe('100');
    setInput(quantity, '101');
    harness.detectChanges();
    expect(button(line, 'Update').disabled).toBe(true);
    http.expectNone(cartUrl + '/items/77');
    setInput(quantity, '100');
    harness.detectChanges();
    button(line, 'Update').click();
    const request = http.expectOne({ method: 'PUT', url: cartUrl + '/items/77' });
    expect(request.request.body).toEqual({ quantity: 100 });
    request.flush(cartResponse({ totalItems: 101, items: [{ ...first, quantity: 100 }, other] }));
    await settle(harness);
    expect(shell.querySelector('a[href="/checkout"]')).not.toBeNull();
  });

  it('updates and deletes by cart line ID and reconciles the 204 before changing the badge', async () => {
    const harness = await open('/cart');
    flushShopping(http, cartResponse());
    await settle(harness);
    const shell = harness.routeNativeElement!;
    button(shell, 'Increase quantity for Test headphones').click();
    const update = http.expectOne({ method: 'PUT', url: cartUrl + '/items/77' });
    expect(update.request.body).toEqual({ quantity: 3 });
    update.flush(cartResponse({ totalItems: 3, items: [cartLine({ quantity: 3 })] }));
    await settle(harness);
    expectCartBadge(shell, 3);
    button(shell, 'Decrease quantity for Test headphones').click();
    const decrease = http.expectOne({ method: 'PUT', url: cartUrl + '/items/77' });
    expect(decrease.request.body).toEqual({ quantity: 2 });
    decrease.flush(cartResponse());
    await settle(harness);
    button(shell, 'Remove Test headphones from cart').click();
    http.expectOne({ method: 'DELETE', url: cartUrl + '/items/77' }).flush(null, noContent);
    await settle(harness);
    expectCartBadge(shell, 2);
    http.expectOne({ method: 'GET', url: cartUrl }).flush(emptyCart);
    await settle(harness);
    expect(shell.textContent).toContain('Your cart is empty');
    expect(shell.querySelector('[aria-label="Cart, 0 items"] .shopping-count')).toBeNull();
  });

  it('requires clear confirmation and reconciles cart and wishlist 204 responses', async () => {
    const harness = await open('/cart');
    flushShopping(http, cartResponse(), saved);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    button(shell, 'Clear cart').click();
    harness.detectChanges();
    button(shell, 'Cancel').click();
    harness.detectChanges();
    http.expectNone({ method: 'DELETE', url: cartUrl });
    button(shell, 'Clear cart').click();
    harness.detectChanges();
    button(shell, 'Remove all').click();
    http.expectOne({ method: 'DELETE', url: cartUrl }).flush(null, noContent);
    http.expectOne({ method: 'GET', url: cartUrl }).flush(emptyCart);
    await harness.navigateByUrl('/wishlist');
    button(shell, 'Clear wishlist').click();
    harness.detectChanges();
    button(shell, 'Remove all').click();
    http.expectOne({ method: 'DELETE', url: wishlistUrl }).flush(null, noContent);
    http.expectOne({ method: 'GET', url: wishlistUrl }).flush(emptyWishlist);
    await settle(harness);
    expect(shell.textContent).toContain('Your wishlist is empty');
    expect(shell.textContent).toContain('Wishlist cleared');
  });

  it('keeps unavailable cart lines visible and reconciles an inventory conflict', async () => {
    const harness = await open('/cart');
    flushShopping(http, cartResponse());
    await settle(harness);
    const shell = harness.routeNativeElement!;
    button(shell, 'Increase quantity for Test headphones').click();
    http
      .expectOne({ method: 'PUT', url: cartUrl + '/items/77' })
      .flush(
        { Message: 'Requested quantity exceeds available stock.' },
        { status: 409, statusText: 'Conflict' },
      );
    http.expectOne({ method: 'GET', url: cartUrl }).flush(
      cartResponse({
        canCheckout: false,
        items: [cartLine({ availableStock: 1, isAvailable: false })],
      }),
    );
    await settle(harness);
    expect(shell.querySelector('.notice[role=alert]')?.textContent).toContain(
      'exceeds available stock',
    );
    expect(shell.textContent).toContain('Available stock: 1');
    expect(shell.querySelector('.checkout-blocked')).not.toBeNull();
    expect(TestBed.inject(CartStore).canCheckout()).toBe(false);
    const quantity = shell.querySelector<HTMLInputElement>('app-cart-line input')!;
    setInput(quantity, '0');
    harness.detectChanges();
    expect(quantity.getAttribute('aria-invalid')).toBe('true');
    expect(button(shell, 'Update').disabled).toBe(true);
    setInput(quantity, '1');
    harness.detectChanges();
    quantity.form!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    const update = http.expectOne({ method: 'PUT', url: cartUrl + '/items/77' });
    expect(update.request.body).toEqual({ quantity: 1 });
    update.flush(
      cartResponse({ totalItems: 1, items: [cartLine({ quantity: 1, availableStock: 1 })] }),
    );
    await settle(harness);
    expect(shell.querySelector('.checkout-blocked')).toBeNull();
  });

  it('keeps an inactive cart item removable and hides its quantity controls', async () => {
    const harness = await open('/cart');
    flushShopping(
      http,
      cartResponse({ canCheckout: false, items: [cartLine({ isAvailable: false })] }),
    );
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('This item is unavailable');
    expect(shell.querySelector('app-cart-line input')).toBeNull();
    expect(button(shell, 'Remove Test headphones from cart').disabled).toBe(false);
  });

  it('saves an active out-of-stock product and reconciles a duplicate save', async () => {
    const harness = await open('/products');
    fillCatalog();
    flushShopping(http);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const heart = button(shell, 'Save to wishlist: Test speaker');
    heart.click();
    heart.click();
    const save = http.expectOne({ method: 'POST', url: wishlistUrl + '/18' });
    expect(save.request.body).toBeNull();
    harness.detectChanges();
    expect(heart.getAttribute('aria-pressed')).toBe('false');
    save.flush({ ...saved, items: [wishlistItem({ productId: 18, isInStock: false })] });
    await settle(harness);
    expect(heart.getAttribute('aria-pressed')).toBe('true');
    expect(shell.querySelector('[aria-label="Wishlist, 1 saved"]')).not.toBeNull();
    button(shell, 'Save to wishlist: Test headphones').click();
    http
      .expectOne({ method: 'POST', url: wishlistUrl + '/17' })
      .flush(
        { Message: 'Product is already in your wishlist.' },
        { status: 409, statusText: 'Conflict' },
      );
    http.expectOne({ method: 'GET', url: wishlistUrl }).flush({
      ...saved,
      items: [wishlistItem(), wishlistItem({ id: 89, productId: 18 })],
      totalItems: 2,
    });
    await settle(harness);
    expect(button(shell, 'Save to wishlist: Test headphones').getAttribute('aria-pressed')).toBe(
      'true',
    );
    expect(shell.querySelector('.feedback[role=alert]')?.textContent).toContain(
      'already in your wishlist',
    );
    expect(shell.querySelector('[aria-label="Wishlist, 2 saved"]')).not.toBeNull();
  });

  it('renders wishlist prices and removes inactive items by product ID while cart adds keep wishlist state', async () => {
    const entries = [
      wishlistItem({
        pricing: {
          originalPrice: 299,
          finalPrice: 249,
          discountAmount: 50,
          discountId: 9,
          discountName: 'Audio offer',
          hasDiscount: true,
        },
      }),
      wishlistItem({ id: 89, productId: 18, productName: 'Retired speaker', isActive: false }),
      wishlistItem({ id: 90, productId: 19, productName: 'Out of stock tablet', isInStock: false }),
    ];
    const harness = await open('/wishlist');
    flushShopping(http, emptyCart, { ...saved, items: entries, totalItems: 3 });
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const cards = shell.querySelectorAll('.saved-product');
    expect(cards[0].textContent).toContain('249.00');
    expect(cards[0].querySelector('s')?.textContent).toContain('299.00');
    expect(cards[1].querySelector('a')).toBeNull();
    expect(cards[1].textContent).toContain('Product unavailable');
    expect(cards[2].textContent).toContain('Out of stock');
    expect(button(shell, 'Add to cart: Retired speaker').disabled).toBe(true);
    expect(button(shell, 'Add to cart: Out of stock tablet').disabled).toBe(true);
    button(shell, 'Add to cart: Test headphones').click();
    const add = http.expectOne({ method: 'POST', url: cartUrl + '/items' });
    expect(add.request.body).toEqual({ productId: 17, quantity: 1 });
    add.flush(cartResponse());
    await settle(harness);
    expectCartBadge(shell, 2);
    expect(TestBed.inject(WishlistStore).count()).toBe(3);
    http.expectNone((request) => request.url.startsWith(wishlistUrl));
    button(shell, 'Remove from wishlist: Retired speaker').click();
    http.expectOne({ method: 'DELETE', url: wishlistUrl + '/18' }).flush(null, noContent);
    http.expectOne({ method: 'GET', url: wishlistUrl }).flush({
      ...saved,
      items: [entries[0], entries[2]],
      totalItems: 2,
    });
    await settle(harness);
    expect(shell.textContent).not.toContain('Retired speaker');
    expect(TestBed.inject(WishlistStore).savedProductIds().has(18)).toBe(false);
  });

  it('matches the wishlist exists response without using it for initial state', async () => {
    const harness = await open('/wishlist');
    flushShopping(http);
    await settle(harness);
    let exists = false;
    TestBed.inject(WishlistApi)
      .exists(17)
      .subscribe((response) => {
        exists = response.exists;
      });
    http.expectOne({ method: 'GET', url: wishlistUrl + '/17/exists' }).flush({ exists: true });
    expect(exists).toBe(true);
  });

  it('offers retry for an initial error and never repeats an ambiguous write', async () => {
    const harness = await open('/cart');
    http.expectOne(cartUrl).error(new ProgressEvent('error'));
    http.expectOne(wishlistUrl).flush(emptyWishlist);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Your cart could not be loaded');
    button(shell, 'Try again').click();
    http.expectOne({ method: 'GET', url: cartUrl }).flush(cartResponse());
    await settle(harness);
    button(shell, 'Increase quantity for Test headphones').click();
    http.expectOne({ method: 'PUT', url: cartUrl + '/items/77' }).error(new ProgressEvent('error'));
    http.expectOne({ method: 'GET', url: cartUrl }).flush(cartResponse());
    await settle(harness);
    expect(shell.querySelector('.notice[role=alert]')?.textContent).toContain(
      'could not be confirmed',
    );
    http.expectNone({ method: 'PUT', url: cartUrl + '/items/77' });
  });

  it('shows field validation and reconciles a missing cart line after a 404', async () => {
    const harness = await open('/cart');
    flushShopping(http, cartResponse());
    await settle(harness);
    const shell = harness.routeNativeElement!;
    button(shell, 'Increase quantity for Test headphones').click();
    http
      .expectOne({ method: 'PUT', url: cartUrl + '/items/77' })
      .flush(
        { title: 'Validation failed.', errors: { Quantity: ['Please select another quantity.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await settle(harness);
    expect(shell.querySelector('.notice[role=alert]')?.textContent).toContain(
      'Please select another quantity',
    );
    expectCartBadge(shell, 2);
    http.expectNone({ method: 'GET', url: cartUrl });

    button(shell, 'Remove Test headphones from cart').click();
    http
      .expectOne({ method: 'DELETE', url: cartUrl + '/items/77' })
      .flush({ Message: 'Cart item not found.' }, { status: 404, statusText: 'Not Found' });
    http.expectOne({ method: 'GET', url: cartUrl }).flush(emptyCart);
    await settle(harness);
    expect(shell.querySelector('.notice[role=alert]')?.textContent).toContain(
      'Cart item not found',
    );
    expect(shell.textContent).toContain('Your cart is empty');
  });

  it('clears and isolates both collections across account changes and logout', async () => {
    const harness = await open('/wishlist');
    flushShopping(http, cartResponse(), saved);
    await settle(harness);
    const cart = TestBed.inject(CartStore);
    const wishlist = TestBed.inject(WishlistStore);
    cart.add(17, 1);
    wishlist.refresh();
    const oldWrite = http.expectOne({ method: 'POST', url: cartUrl + '/items' });
    const oldRead = http.expectOne({ method: 'GET', url: wishlistUrl });
    const auth = TestBed.inject(AuthService);
    auth.login({ email: 'other@example.test', password: 'FixturePassword1' }).subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(), userId: 5 });
    expect(cart.cart()).toBeNull();
    expect(wishlist.savedProductIds().size).toBe(0);
    oldWrite.flush(cartResponse({ totalItems: 23 }));
    expect(cart.totalQuantity()).toBeNull();
    await settle(harness);
    expect(oldRead.cancelled).toBe(true);
    flushShopping(http, emptyCart, saved);
    await settle(harness);
    expect(cart.totalQuantity()).toBe(0);
    expect(wishlist.count()).toBe(1);
    wishlist.remove(17);
    const logoutWrite = http.expectOne({ method: 'DELETE', url: wishlistUrl + '/17' });
    auth.logout();
    expect(wishlist.count()).toBeNull();
    await settle(harness);
    expect(logoutWrite.cancelled).toBe(true);
    http.expectOne((request) => request.url === catalogUrl).flush(productPage());
    http.expectNone(
      (request) => request.url.startsWith(cartUrl) || request.url.startsWith(wishlistUrl),
    );
  });

  it.each([401, 403])(
    'uses existing authorization handling when a mutation returns HTTP %i',
    async (status) => {
      const harness = await open('/cart');
      flushShopping(http, cartResponse(), saved);
      await settle(harness);
      const shell = harness.routeNativeElement!;
      button(shell, 'Increase quantity for Test headphones').click();
      http
        .expectOne({ method: 'PUT', url: cartUrl + '/items/77' })
        .flush(null, { status, statusText: status === 401 ? 'Unauthorized' : 'Forbidden' });
      await settle(harness);
      const router = TestBed.inject(Router);
      expect(router.url).toBe(status === 401 ? '/login?returnUrl=%2Fcart' : '/access-denied');
      if (status === 401) {
        expect(TestBed.inject(CartStore).totalQuantity()).toBeNull();
        expect(TestBed.inject(WishlistStore).count()).toBeNull();
      }
      http.expectNone(
        (request) => request.url.startsWith(cartUrl) || request.url.startsWith(wishlistUrl),
      );
    },
  );

  it.each(['/products?search=audio', '/products/17#product-reviews'])(
    'preserves the safe guest return URL %s without replaying the shopping action after login',
    async (returnUrl) => {
      const harness = await open(returnUrl, []);
      const details = returnUrl.startsWith('/products/17');
      if (details) fillDetails();
      else fillCatalog();
      await settle(harness);
      if (details) fillDetailsSections();
      const shell = harness.routeNativeElement!;
      (details
        ? button(shell, 'Save to wishlist: Test headphones')
        : button(shell, 'Add to cart: Test headphones')
      ).click();
      await settle(harness);
      const router = TestBed.inject(Router);
      expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(returnUrl);
      http.expectNone(
        (request) => request.url.startsWith(cartUrl) || request.url.startsWith(wishlistUrl),
      );
      setInput(shell.querySelector<HTMLInputElement>('#login-email')!, 'shopper@example.test');
      setInput(shell.querySelector<HTMLInputElement>('#login-password')!, 'FixturePassword1');
      shell
        .querySelector('app-auth-frame form')!
        .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      http.expectOne(api + '/auth/login').flush(authFixture());
      await settle(harness);
      expect(router.url).toBe(returnUrl);
      flushShopping(http);
      if (details) fillDetails();
      else fillCatalog();
      await settle(harness);
      if (details) fillDetailsSections();
      http.expectNone(
        (request) => request.url.startsWith(cartUrl) || request.url.startsWith(wishlistUrl),
      );
    },
  );

  it.each(['Admin', 'StoreManager'])(
    'suppresses shopping actions and requests for %s',
    async (role) => {
      const harness = await open('/products', [role]);
      fillCatalog();
      await settle(harness);
      const shell = harness.routeNativeElement!;
      expect(shell.querySelector('app-product-shopping-actions button')).toBeNull();
      expect(shell.querySelector('app-store-header a[href="/wishlist"]')).toBeNull();
      TestBed.inject(CartStore).add(17, 1);
      TestBed.inject(WishlistStore).toggle(17);
      http.expectNone(
        (request) => request.url.startsWith(cartUrl) || request.url.startsWith(wishlistUrl),
      );
    },
  );
});
