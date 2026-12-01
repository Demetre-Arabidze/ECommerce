import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { authFixture } from './auth.fixtures';
import { SESSION_KEY } from './auth-session';
import { AuthService } from './auth.service';
import { acceptsBearerToken, jwtInterceptor } from './jwt.interceptor';

const profileEndpoint = environment.apiBaseUrl + '/users/me';

describe('JWT request scope', () => {
  it.each([
    ['/api/users/me', true],
    ['https://store.example/api/categories?q=test', true],
    ['/api/auth/login?source=header', false],
    ['/api/auth/%72egister/', false],
    ['/api-other/users/me', false],
    ['/assets/cover.jpg', false],
    ['https://elsewhere.example/api/users/me', false],
    ['//elsewhere.example/api/users/me', false],
    ['/api/../assets/cover.jpg', false],
    ['/api/%2F..%2Fassets/cover.jpg', false],
  ])('matches the configured relative production API scope', (request, expected) => {
    expect(acceptsBearerToken(request, '/api', 'https://store.example/')).toBe(expected);
  });

  it('honors the development API origin and rejects a same-path request on the storefront', () => {
    const api = 'https://localhost:7069/api';
    const site = 'http://localhost:4200/';
    expect(acceptsBearerToken(api + '/users/me', api, site)).toBe(true);
    expect(acceptsBearerToken('/api/users/me', api, site)).toBe(false);
  });
});

describe('JWT interceptor', () => {
  let http: HttpTestingController;
  let client: HttpClient;
  let auth: AuthService;
  let router: Router;
  const session = authFixture();

  beforeEach(() => {
    sessionStorage.setItem(
      SESSION_KEY,
      JSON.stringify({
        ...session,
        expiresAt: new Date(Date.now() + 60_000).toISOString(),
      }),
    );
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([jwtInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    client = TestBed.inject(HttpClient);
    router = TestBed.inject(Router);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => {
    try {
      http.verify();
    } finally {
      TestBed.resetTestingModule();
      sessionStorage.removeItem(SESSION_KEY);
    }
  });

  it('attaches an active token to the API and keeps it off external requests', () => {
    client.get(profileEndpoint).subscribe();
    const profile = http.expectOne(profileEndpoint);
    expect(profile.request.headers.get('Authorization')).toBe('Bearer ' + session.token);
    expect(profile.request.redirect).toBe('error');
    profile.flush({});

    const external = 'https://images.example.test/api/photo';
    client.get(external).subscribe();
    const request = http.expectOne(external);
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
  });

  it('clears the session and opens login on an authenticated API 401', () => {
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    const report = vi.fn();
    client.get(profileEndpoint).subscribe({ error: report });
    http.expectOne(profileEndpoint).flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(report).toHaveBeenCalledOnce();
    expect(auth.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
    expect(navigate).toHaveBeenCalledWith(
      router.createUrlTree(['/login'], { queryParams: { returnUrl: '/' } }),
      { replaceUrl: true },
    );
  });

  it('keeps the current session on a 403 and opens access denied once', () => {
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    client.get(profileEndpoint).subscribe({ error: () => {} });
    http.expectOne(profileEndpoint).flush(null, { status: 403, statusText: 'Forbidden' });
    expect(auth.isAuthenticated()).toBe(true);
    expect(sessionStorage.getItem(SESSION_KEY)).not.toBeNull();
    expect(navigate).toHaveBeenCalledWith('/access-denied', { replaceUrl: true });
  });

  it('leaves authentication requests anonymous and a failed login does not clear the session', () => {
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    auth
      .login({ email: 'shopper@example.test', password: 'FixturePassword1' })
      .subscribe({ error: () => {} });
    const login = http.expectOne(environment.apiBaseUrl + '/auth/login');
    expect(login.request.headers.has('Authorization')).toBe(false);
    login.flush(
      { Message: 'Invalid email or password.' },
      { status: 401, statusText: 'Unauthorized' },
    );
    client.post(environment.apiBaseUrl + '/auth/register', {}).subscribe();
    const register = http.expectOne(environment.apiBaseUrl + '/auth/register');
    expect(register.request.headers.has('Authorization')).toBe(false);
    register.flush({});
    expect(auth.isAuthenticated()).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
  });

  it.each([401, 403])('ignores a delayed %s from the previous session', (status) => {
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    client.get(profileEndpoint).subscribe({ error: () => {} });
    const previous = http.expectOne(profileEndpoint);
    auth.login({ email: 'staff@example.test', password: 'FixturePassword1' }).subscribe();
    http
      .expectOne(environment.apiBaseUrl + '/auth/login')
      .flush(authFixture(['Admin'], 'fixture.new.signature'));

    previous.flush(null, { status, statusText: 'Old response' });
    expect(auth.hasAdministratorAccess()).toBe(true);
    expect(sessionStorage.getItem(SESSION_KEY)).not.toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });
});
