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
import { AddressDto } from '../addresses/address.models';
import { productPage } from '../catalog/product.fixtures';
import { cartResponse, cartUrl, flushShopping, wishlistUrl } from '../shopping/shopping.fixtures';
import { dashboardUrl, emptyDashboard } from '../staff/dashboard/dashboard.fixtures';

const api = environment.apiBaseUrl;
const profileUrl = api + '/users/me';
const passwordUrl = profileUrl + '/password';
const addresses = api + '/addresses';
const profile = {
  id: 4,
  firstName: 'Test',
  lastName: 'Customer',
  email: 'shopper@example.test',
  roles: ['Customer'],
  createdAt: '0001-01-01T00:00:00',
};
const home: AddressDto = {
  id: 7,
  recipientName: 'Fixture Shopper',
  phoneNumber: '+995 555 00 00 00',
  addressLine: '12 Fixture Street',
  city: 'Tbilisi',
  postalCode: '0101',
  country: 'Georgia',
  isDefault: true,
  createdAt: '2026-11-01T12:00:00Z',
};
const office: AddressDto = { ...home, id: 8, addressLine: '21 Fixture Avenue', isDefault: false };
const noContent = { status: 204, statusText: 'No Content' };

describe('Customer account area', () => {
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

  async function open(path: string, roles: readonly string[] = ['Customer']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    http.expectOne(api + '/categories').flush([]);
    await settle(harness);
    if (roles.includes('Customer')) flushShopping(http, cartResponse());
    await settle(harness);
    return harness;
  }

  function button(shell: HTMLElement, label: string) {
    const match = [...shell.querySelectorAll('button')].find(
      (item) => (item.getAttribute('aria-label') ?? item.textContent?.trim()) === label,
    );
    expect(match, label).toBeDefined();
    return match!;
  }

  function set(shell: HTMLElement, id: string, value: string) {
    const input = shell.querySelector<HTMLInputElement>('#' + id)!;
    input.value = value;
    input.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function submit(shell: HTMLElement, selector: string) {
    shell
      .querySelector(selector + ' form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  function getAddresses() {
    return http.expectOne({ method: 'GET', url: addresses });
  }

  function switchAccount() {
    TestBed.inject(AuthService)
      .login({ email: 'different@example.test', password: 'FixturePassword1' })
      .subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(), userId: 5, firstName: 'Second' });
  }

  it.each(['/account', '/account/profile', '/account/security', '/account/addresses'])(
    'guards %s and preserves an internal sign-in return URL',
    async (path) => {
      const harness = await open(path, []);
      const router = TestBed.inject(Router);
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
      expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(path);
      http.expectNone(profileUrl);
      http.expectNone(addresses);
    },
  );

  it('lets staff manage profile and security while keeping customer resources protected', async () => {
    const harness = await open('/account', ['StoreManager']);
    http.expectOne(profileUrl).flush({ ...profile, roles: ['StoreManager'] });
    await settle(harness);
    const shell = harness.routeNativeElement!;
    const sidebar = shell.querySelector('.account-nav')!;
    expect(sidebar.querySelector('a[href="/staff/dashboard"]')).not.toBeNull();
    for (const path of ['/account/addresses', '/orders', '/wishlist']) {
      expect(sidebar.querySelector('a[href="' + path + '"]')).toBeNull();
    }
    await harness.navigateByUrl('/account/profile');
    expect(shell.querySelector('#profile-first-name')).not.toBeNull();
    await harness.navigateByUrl('/account/security');
    expect(shell.querySelector('#security-current-password')).not.toBeNull();
    await harness.navigateByUrl('/account/addresses');
    expect(shell.querySelector('h1')?.textContent).toBe('Access denied');
    http.expectNone(profileUrl);
    http.expectNone(addresses);
  });

  it('shares one profile read and updates both headers without replacing the session or reloading shopping', async () => {
    const harness = await open('/account', ['Customer', 'StoreManager']);
    const auth = TestBed.inject(AuthService);
    const session = auth.activeSession();
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Loading your profile');
    http
      .expectOne({ method: 'GET', url: profileUrl })
      .flush({ ...profile, roles: ['Customer', 'StoreManager'] });
    await settle(harness);
    expect(shell.querySelector('.profile')?.textContent).toContain(profile.email);
    expect(shell.querySelector('.profile')?.textContent).not.toContain('0001');
    for (const path of ['/orders', '/wishlist', '/account/addresses', '/staff/dashboard']) {
      expect(shell.querySelector('.account-nav a[href="' + path + '"]')).not.toBeNull();
    }
    await harness.navigateByUrl('/account/profile');
    await settle(harness);
    expect(shell.querySelector<HTMLInputElement>('#profile-first-name')?.value).toBe('Test');
    set(shell, 'profile-first-name', ' Updated ');
    submit(shell, 'app-profile-page');
    submit(shell, 'app-profile-page');
    const write = http.expectOne({ method: 'PUT', url: profileUrl });
    expect(write.request.body).toEqual({ firstName: 'Updated', lastName: 'Customer' });
    write.flush({ ...profile, firstName: 'Updated', roles: ['Customer', 'StoreManager'] });
    await settle(harness);
    expect(shell.querySelector('app-profile-page [role=status]')?.textContent).toContain(
      'Profile saved',
    );
    expect(shell.querySelector('.identity')?.textContent?.trim()).toBe('Updated');
    expect(auth.activeSession()).toBe(session);
    expect(auth.roles()).toEqual(['Customer', 'StoreManager']);
    expect(JSON.parse(sessionStorage.getItem(SESSION_KEY)!).firstName).toBe('Updated');
    http.expectNone(cartUrl);
    http.expectNone(wishlistUrl);
    http.expectNone(profileUrl);
    await harness.navigateByUrl('/staff/dashboard');
    http.expectOne({ method: 'GET', url: dashboardUrl }).flush(emptyDashboard);
    expect(harness.routeNativeElement?.querySelector('.staff-name')?.textContent?.trim()).toBe(
      'Updated',
    );
  });

  it('retries profile reads and validates names and backend field errors with a cancel action', async () => {
    const harness = await open('/account/profile');
    const shell = harness.routeNativeElement!;
    http
      .expectOne(profileUrl)
      .flush({ Message: 'Try later.' }, { status: 500, statusText: 'Server Error' });
    await settle(harness);
    expect(shell.textContent).toContain('Try later.');
    button(shell, 'Try again').click();
    await settle(harness);
    http.expectOne({ method: 'GET', url: profileUrl }).flush(profile);
    await settle(harness);
    set(shell, 'profile-first-name', 'A');
    submit(shell, 'app-profile-page');
    harness.detectChanges();
    expect(shell.querySelector('#profile-first-name-error')?.textContent).toContain(
      'at least 2 characters',
    );
    set(shell, 'profile-last-name', ' '.repeat(5));
    submit(shell, 'app-profile-page');
    harness.detectChanges();
    expect(shell.querySelector('#profile-last-name-error')?.textContent).toContain('required');
    http.expectNone({ method: 'PUT', url: profileUrl });
    set(shell, 'profile-first-name', 'Updated');
    set(shell, 'profile-last-name', 'Fixture');
    submit(shell, 'app-profile-page');
    http
      .expectOne({ method: 'PUT', url: profileUrl })
      .flush(
        { title: 'Validation failed.', errors: { FirstName: ['Check your first name.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await settle(harness);
    expect(shell.querySelector('#profile-first-name-error')?.textContent).toContain(
      'Check your first name',
    );
    button(shell, 'Cancel').click();
    await settle(harness);
    expect(shell.querySelector<HTMLInputElement>('#profile-first-name')?.value).toBe('Test');
    expect(shell.querySelector('#profile-first-name-error')).toBeNull();
  });

  it('validates password requirements, confirmation, and difference from the current password', async () => {
    const harness = await open('/account/security');
    const shell = harness.routeNativeElement!;
    set(shell, 'security-current-password', 'FixturePassword1');
    set(shell, 'security-new-password', 'lowercase');
    set(shell, 'security-confirm-password', 'different');
    submit(shell, 'app-security-page');
    harness.detectChanges();
    expect(shell.querySelector('#security-new-password-error')?.textContent).toContain(
      'at least 8 characters',
    );
    expect(shell.querySelector('#security-confirm-password-error')?.textContent).toContain(
      'do not match',
    );
    set(shell, 'security-new-password', 'FixturePassword1');
    set(shell, 'security-confirm-password', 'FixturePassword1');
    submit(shell, 'app-security-page');
    harness.detectChanges();
    expect(shell.querySelector('#security-new-password-error')?.textContent).toContain(
      'different password',
    );
    http.expectNone(profileUrl);
    http.expectNone(passwordUrl);
  });

  it('keeps the session on password failure and requires sign-in after a single successful write', async () => {
    const harness = await open('/account/security', ['Admin']);
    const shell = harness.routeNativeElement!;
    const auth = TestBed.inject(AuthService);
    const session = auth.activeSession();
    const persisted = sessionStorage.getItem(SESSION_KEY);
    set(shell, 'security-current-password', 'FixturePassword1');
    set(shell, 'security-new-password', 'NewFixturePassword2');
    set(shell, 'security-confirm-password', 'NewFixturePassword2');
    submit(shell, 'app-security-page');
    http
      .expectOne({ method: 'PUT', url: passwordUrl })
      .flush(
        { Message: 'Current password is incorrect.' },
        { status: 400, statusText: 'Bad Request' },
      );
    await settle(harness);
    expect(shell.querySelector('#security-current-password-error')?.textContent).toContain(
      'incorrect',
    );
    expect(auth.activeSession()).toBe(session);
    expect(sessionStorage.getItem(SESSION_KEY)).toBe(persisted);
    set(shell, 'security-current-password', 'CorrectFixturePassword1');
    button(shell, 'Show new password').click();
    harness.detectChanges();
    expect(shell.querySelector<HTMLInputElement>('#security-new-password')?.type).toBe('text');
    submit(shell, 'app-security-page');
    submit(shell, 'app-security-page');
    const write = http.expectOne({ method: 'PUT', url: passwordUrl });
    expect(write.request.body).toEqual({
      currentPassword: 'CorrectFixturePassword1',
      newPassword: 'NewFixturePassword2',
      confirmNewPassword: 'NewFixturePassword2',
    });
    write.flush({ message: 'Password changed successfully.' });
    await settle(harness);
    const router = TestBed.inject(Router);
    expect(router.url).toBe('/login?returnUrl=%2Faccount%2Fsecurity');
    expect(harness.routeNativeElement?.querySelector('[role=status]')?.textContent).toContain(
      'Password changed. Sign in again with your new password.',
    );
    expect(harness.routeNativeElement?.querySelector<HTMLInputElement>('#login-password')?.value).toBe('');
    expect(auth.activeSession()).toBeNull();
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
    http.expectNone(api + '/auth/login');
  });

  it('clears a revoked session on a password request and returns to sign-in without success feedback', async () => {
    const harness = await open('/account/security', ['Admin']);
    const shell = harness.routeNativeElement!;
    set(shell, 'security-current-password', 'FixturePassword1');
    set(shell, 'security-new-password', 'NewFixturePassword2');
    set(shell, 'security-confirm-password', 'NewFixturePassword2');
    submit(shell, 'app-security-page');
    http.expectOne(passwordUrl).flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle(harness);

    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Faccount%2Fsecurity');
    expect(harness.routeNativeElement?.textContent).not.toContain('Password changed.');
    expect(TestBed.inject(AuthService).activeSession()).toBeNull();
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
    http.expectNone(passwordUrl);
  });

  it('loads an empty address collection and creates a new address with the reused form', async () => {
    const harness = await open('/account/addresses');
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain('Loading saved addresses');
    getAddresses().flush([]);
    await settle(harness);
    expect(shell.textContent).toContain('no saved addresses');
    button(shell, 'Add address').click();
    await settle(harness);
    submit(shell, 'app-address-form');
    harness.detectChanges();
    expect(shell.querySelector('#account-address-recipientName-error')).not.toBeNull();
    for (const field of [
      'recipientName',
      'phoneNumber',
      'addressLine',
      'city',
      'postalCode',
      'country',
    ] as const) {
      set(shell, 'account-address-' + field, home[field]);
    }
    submit(shell, 'app-address-form');
    submit(shell, 'app-address-form');
    const write = http.expectOne({ method: 'POST', url: addresses });
    const { id, isDefault, createdAt, ...fields } = home;
    expect(write.request.body).toEqual({ ...fields, isDefault: false });
    write.flush(home, { status: 201, statusText: 'Created' });
    await settle(harness);
    getAddresses().flush([home]);
    await settle(harness);
    expect(shell.querySelector('.default-label')?.textContent).toContain('Default address');
    expect(shell.querySelector('app-address-text')?.textContent).toContain(home.addressLine);
  });

  it('cancels a password request and clears the form on account switch', async () => {
    const harness = await open('/account/security');
    const shell = harness.routeNativeElement!;
    set(shell, 'security-current-password', 'FixturePassword1');
    set(shell, 'security-new-password', 'NewFixturePassword2');
    set(shell, 'security-confirm-password', 'NewFixturePassword2');
    submit(shell, 'app-security-page');
    const stale = http.expectOne({ method: 'PUT', url: passwordUrl });
    switchAccount();
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    expect(
      [...shell.querySelectorAll<HTMLInputElement>('app-security-page input')].map(
        (input) => input.value,
      ),
    ).toEqual(['', '', '']);
    flushShopping(http);
    http.expectNone(passwordUrl);
    expect(shell.querySelector('app-security-page [role=status]')).toBeNull();
  });

  it('reads an address before editing and submits only supported update fields', async () => {
    const harness = await open('/account/addresses');
    getAddresses().flush([home]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    button(shell, 'Edit address at ' + home.addressLine).click();
    await settle(harness);
    expect(shell.textContent).toContain('Loading address');
    http.expectOne({ method: 'GET', url: addresses + '/7' }).flush(home);
    await settle(harness);
    expect(shell.querySelector<HTMLInputElement>('#account-address-addressLine')?.value).toBe(
      home.addressLine,
    );
    set(shell, 'account-address-postalCode', '0102');
    submit(shell, 'app-address-form');
    const update = http.expectOne({ method: 'PUT', url: addresses + '/7' });
    expect(update.request.body).toMatchObject({ postalCode: '0102' });
    expect(update.request.body).not.toHaveProperty('isDefault');
    update.flush(
      { title: 'Validation failed.', errors: { PostalCode: ['Check the postal code.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle(harness);
    expect(shell.querySelector('#account-address-postalCode-error')?.textContent).toContain(
      'Check the postal code',
    );
    set(shell, 'account-address-postalCode', '0103');
    submit(shell, 'app-address-form');
    http.expectOne({ method: 'PUT', url: addresses + '/7' }).flush({ ...home, postalCode: '0103' });
    await settle(harness);
    getAddresses().flush([{ ...home, postalCode: '0103' }]);
    await settle(harness);
    expect(shell.textContent).toContain('0103');
  });

  it('reconciles setting a default and deleting it, then checkout selects the server-promoted address', async () => {
    const harness = await open('/account/addresses');
    getAddresses().flush([home, office]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    button(shell, 'Set default address to ' + office.addressLine).click();
    http.expectOne({ method: 'PUT', url: addresses + '/8/default' }).flush(null, noContent);
    await settle(harness);
    getAddresses().flush([
      { ...home, isDefault: false },
      { ...office, isDefault: true },
    ]);
    await settle(harness);
    expect(shell.querySelector('.default-label')?.parentElement?.textContent).toContain(
      office.addressLine,
    );
    button(shell, 'Delete address at ' + office.addressLine).click();
    harness.detectChanges();
    button(shell, 'Keep address').click();
    http.expectNone({ method: 'DELETE', url: addresses + '/8' });
    button(shell, 'Delete address at ' + office.addressLine).click();
    harness.detectChanges();
    button(shell, 'Delete address').click();
    http.expectOne({ method: 'DELETE', url: addresses + '/8' }).flush(null, noContent);
    await settle(harness);
    getAddresses().flush([home]);
    await settle(harness);
    expect(shell.querySelector('.default-label')?.parentElement?.textContent).toContain(
      home.addressLine,
    );
    expect(shell.querySelector('.address-cards')?.textContent).not.toContain(office.addressLine);
    await harness.navigateByUrl('/checkout');
    http.expectOne({ method: 'GET', url: cartUrl }).flush(cartResponse());
    await settle(harness);
    getAddresses().flush([home]);
    await settle(harness);
    expect(
      shell.querySelector<HTMLInputElement>('input[name="shipping-address"][value="7"]')?.checked,
    ).toBe(true);
    expect(shell.querySelector('input[name="shipping-address"][value="8"]')).toBeNull();
    const preview = http.expectOne({ method: 'POST', url: api + '/orders/checkout-preview' });
    expect(preview.request.body).toEqual({ addressId: home.id, paymentMethod: 1 });
    const reviewed = cartResponse();
    preview.flush({
      confirmationToken: 'v1.' + 'a'.repeat(96),
      expiresAt: '2030-01-01T00:00:00Z',
      purchase: {
        addressId: home.id, shippingAddress: home, paymentMethod: 1, currency: 'GEL',
        items: reviewed.items.map((item) => ({ ...item, discountId: 5 })),
        subtotal: reviewed.subtotal, discountAmount: reviewed.discountAmount,
        shippingCost: 0, taxAmount: 0, totalAmount: reviewed.totalPrice,
      },
    });
    await settle(harness);
    expect(shell.querySelector('.summary')?.textContent).toContain(home.addressLine);
  });

  it('shows address load errors and reconciles a conflict without another mutation', async () => {
    const harness = await open('/account/addresses');
    const shell = harness.routeNativeElement!;
    getAddresses().flush({ Message: 'Try later.' }, { status: 500, statusText: 'Server Error' });
    await settle(harness);
    button(shell, 'Try again').click();
    await settle(harness);
    getAddresses().flush([home, office]);
    await settle(harness);
    button(shell, 'Set default address to ' + office.addressLine).click();
    http
      .expectOne({ method: 'PUT', url: addresses + '/8/default' })
      .flush({ Message: 'Address changed elsewhere.' }, { status: 409, statusText: 'Conflict' });
    await settle(harness);
    getAddresses().flush([home]);
    await settle(harness);
    expect(shell.querySelector('app-account-addresses [role=alert]')?.textContent).toContain(
      'Address changed elsewhere',
    );
    http.expectNone({ method: 'PUT', url: addresses + '/8/default' });
  });

  it('cancels stale address reads on account switch and clears account data on sign-out', async () => {
    const harness = await open('/account/addresses');
    const stale = getAddresses();
    switchAccount();
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    flushShopping(http, cartResponse());
    getAddresses().flush([office]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.textContent).toContain(office.addressLine);
    expect(shell.textContent).not.toContain(home.addressLine);
    button(shell.querySelector('.account-nav')!, 'Sign out').click();
    await settle(harness);
    http.expectOne((request) => request.url === api + '/products').flush(productPage());
    expect(TestBed.inject(Router).url).toBe('/');
    expect(shell.textContent).not.toContain(office.addressLine);
    http.expectNone(addresses);
  });

  it('cancels an outdated profile request and shows only the next account’s response', async () => {
    const harness = await open('/account');
    const stale = http.expectOne(profileUrl);
    switchAccount();
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    flushShopping(http);
    http
      .expectOne(profileUrl)
      .flush({ ...profile, id: 5, firstName: 'Second', email: 'different@example.test' });
    await settle(harness);
    expect(harness.routeNativeElement?.querySelector('.profile')?.textContent).toContain(
      'different@example.test',
    );
    expect(harness.routeNativeElement?.querySelector('.profile')?.textContent).not.toContain(
      profile.email,
    );
  });
});
