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
import { productPage } from '../catalog/product.fixtures';
import { flushShopping } from '../shopping/shopping.fixtures';
import { dashboardUrl, emptyDashboard } from '../staff/dashboard/dashboard.fixtures';

const api = environment.apiBaseUrl;

describe('Nexora authentication pages', () => {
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

  async function open(url: string): Promise<RouterTestingHarness> {
    const harness = await RouterTestingHarness.create(url);
    http.expectOne(api + '/categories').flush([]);
    harness.detectChanges();
    return harness;
  }

  function setField(harness: RouterTestingHarness, id: string, value: string): void {
    const field = harness.routeNativeElement!.querySelector<HTMLInputElement>('#' + id)!;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function submit(harness: RouterTestingHarness): void {
    harness
      .routeNativeElement!.querySelector('app-auth-frame form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    harness.detectChanges();
  }

  function enterRegistration(harness: RouterTestingHarness): void {
    setField(harness, 'register-first-name', 'Test');
    setField(harness, 'register-last-name', 'Customer');
    setField(harness, 'register-email', 'shopper@example.test');
    setField(harness, 'register-password', 'FixturePassword1');
    setField(harness, 'register-confirm-password', 'FixturePassword1');
  }

  it('validates sign-in fields before calling the API and exposes a password visibility control', async () => {
    const harness = await open('/login');
    setField(harness, 'login-email', 'invalid-email');
    submit(harness);

    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('#login-email-error')?.textContent).toContain('valid email');
    expect(shell.querySelector('#login-password-error')?.textContent).toContain('required');
    http.expectNone(api + '/auth/login');

    const password = shell.querySelector<HTMLInputElement>('#login-password')!;
    shell.querySelector<HTMLButtonElement>('button[aria-label="Show password"]')!.click();
    harness.detectChanges();
    expect(password.type).toBe('text');
    expect(shell.querySelector('button[aria-label="Hide password"]')).not.toBeNull();
  });

  it('prevents duplicate sign-in submissions and resumes an authorized destination', async () => {
    const harness = await open('/login?returnUrl=%2Fcart');
    setField(harness, 'login-email', 'shopper@example.test');
    setField(harness, 'login-password', 'FixturePassword1');
    submit(harness);
    submit(harness);

    expect(
      harness.routeNativeElement?.querySelector<HTMLButtonElement>(
        'app-auth-frame form [type=submit]',
      )?.disabled,
    ).toBe(true);
    http.expectOne({ method: 'POST', url: api + '/auth/login' }).flush(authFixture());

    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(TestBed.inject(Router).url).toBe('/cart');
    flushShopping(http);
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(true);
  });

  it('shows the backend invalid-credentials message on the sign-in page', async () => {
    const harness = await open('/login');
    setField(harness, 'login-email', 'shopper@example.test');
    setField(harness, 'login-password', 'FixturePassword1');
    submit(harness);
    http
      .expectOne(api + '/auth/login')
      .flush(
        { Message: 'Invalid email or password.' },
        { status: 401, statusText: 'Unauthorized' },
      );
    harness.detectChanges();

    expect(TestBed.inject(Router).url).toBe('/login');
    expect(
      harness.routeNativeElement?.querySelector('app-auth-frame form [role=alert]')?.textContent,
    ).toContain('Invalid email or password.');
    expect(
      harness.routeNativeElement?.querySelector<HTMLButtonElement>(
        'app-auth-frame form [type=submit]',
      )?.disabled,
    ).toBe(false);
  });

  it('redirects a signed-in StoreManager to the dashboard by default', async () => {
    const harness = await open('/login');
    setField(harness, 'login-email', 'staff@example.test');
    setField(harness, 'login-password', 'FixturePassword1');
    submit(harness);
    http.expectOne(api + '/auth/login').flush(authFixture(['StoreManager']));
    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(TestBed.inject(Router).url).toBe('/staff/dashboard');
    http.expectOne({ method: 'GET', url: dashboardUrl }).flush(emptyDashboard);
  });

  it.each([
    ['27', 'Try again in 27 seconds.'],
    [null, 'Try again shortly.'],
  ])('explains sign-in rate limiting with Retry-After %s and does not retry', async (header, message) => {
    const harness = await open('/login?returnUrl=%2Fcart');
    setField(harness, 'login-email', 'shopper@example.test');
    setField(harness, 'login-password', 'FixturePassword1');
    submit(harness);
    http.expectOne({ method: 'POST', url: api + '/auth/login' }).flush(null, {
      status: 429,
      statusText: 'Too Many Requests',
      headers: header === null ? {} : { 'Retry-After': header },
    });
    await harness.fixture.whenStable();
    harness.detectChanges();

    const alert = harness.routeNativeElement?.querySelector('app-auth-frame form [role=alert]');
    expect(alert?.textContent).toContain('Too many sign-in attempts.');
    expect(alert?.textContent).toContain(message);
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fcart');
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    http.expectNone(api + '/auth/login');
  });

  it('enforces required names, Identity password rules and password confirmation', async () => {
    const harness = await open('/register');
    enterRegistration(harness);
    setField(harness, 'register-first-name', '   ');
    setField(harness, 'register-password', 'too-simple');
    submit(harness);
    const shell = harness.routeNativeElement!;

    expect(shell.querySelector('#register-first-name-error')?.textContent).toContain('required');
    expect(shell.querySelector('#register-password-error')?.textContent).toContain('uppercase');
    expect(shell.querySelector('#register-confirm-password-error')?.textContent).toContain(
      'do not match',
    );
    http.expectNone(api + '/auth/register');
  });

  it('submits the registration contract and rejects an unauthorized staff return URL', async () => {
    const harness = await open('/register?returnUrl=%2Fstaff%2Fdashboard');
    enterRegistration(harness);
    submit(harness);
    const register = http.expectOne({ method: 'POST', url: api + '/auth/register' });
    expect(register.request.body).toEqual({
      firstName: 'Test',
      lastName: 'Customer',
      email: 'shopper@example.test',
      password: 'FixturePassword1',
      confirmPassword: 'FixturePassword1',
    });
    register.flush(authFixture());
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(TestBed.inject(Router).url).toBe('/');
    flushShopping(http);
    http
      .expectOne(
        (request) => request.url === api + '/products' && request.params.get('pageSize') === '8',
      )
      .flush(productPage([], 1, 8));
    expect(TestBed.inject(AuthService).hasCustomerAccess()).toBe(true);
  });

  it('shows server field validation and an account conflict on the registration page', async () => {
    const harness = await open('/register');
    enterRegistration(harness);
    submit(harness);
    http
      .expectOne(api + '/auth/register')
      .flush(
        { title: 'Validation failed.', errors: { FirstName: ['Choose another first name.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    harness.detectChanges();
    expect(
      harness.routeNativeElement?.querySelector('#register-first-name-error')?.textContent,
    ).toContain('Choose another first name.');

    submit(harness);
    http
      .expectOne(api + '/auth/register')
      .flush(
        { Message: 'An account with this email already exists.' },
        { status: 409, statusText: 'Conflict' },
      );
    harness.detectChanges();
    expect(
      harness.routeNativeElement?.querySelector('app-auth-frame form [role=alert]')?.textContent,
    ).toContain('An account with this email already exists.');
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
  });
});
