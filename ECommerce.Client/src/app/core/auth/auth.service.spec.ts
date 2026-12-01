import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { authFixture } from './auth.fixtures';
import { SESSION_KEY } from './auth-session';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.removeItem(SESSION_KEY);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    try {
      http.verify();
    } finally {
      TestBed.resetTestingModule();
      sessionStorage.removeItem(SESSION_KEY);
      vi.useRealTimers();
    }
  });

  it('starts as a guest when storage is empty', () => {
    const auth = TestBed.inject(AuthService);
    expect(auth.user()).toBeNull();
    expect(auth.isAuthenticated()).toBe(false);
    expect(auth.roles()).toEqual([]);
    expect(auth.hasCustomerAccess()).toBe(false);
  });

  it('restores user metadata and independent Customer and Admin roles', () => {
    const stored = authFixture(['Customer', 'Admin']);
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(stored));

    const auth = TestBed.inject(AuthService);
    expect(auth.user()).toEqual({
      userId: stored.userId,
      email: stored.email,
      firstName: stored.firstName,
      lastName: stored.lastName,
      roles: stored.roles,
    });
    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.hasCustomerAccess()).toBe(true);
    expect(auth.hasStaffAccess()).toBe(true);
    expect(auth.hasAdministratorAccess()).toBe(true);
  });

  it.each([
    '{',
    'null',
    '{}',
    JSON.stringify({ ...authFixture(), token: 'not a compact JWT' }),
    JSON.stringify({ ...authFixture(), roles: [1] }),
    JSON.stringify({ ...authFixture(), expiresAt: 'tomorrow' }),
    JSON.stringify({ ...authFixture(), expiresAt: '2000-01-01T00:00:00Z' }),
  ])('discards malformed or expired stored data', (data) => {
    sessionStorage.setItem(SESSION_KEY, data);
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
  });

  it('clears the session when the server-provided expiry is reached', () => {
    vi.useFakeTimers();
    sessionStorage.setItem(
      SESSION_KEY,
      JSON.stringify(
        authFixture(
          ['Customer'],
          'fixture.session.signature',
          new Date(Date.now() + 1000).toISOString(),
        ),
      ),
    );
    const auth = TestBed.inject(AuthService);
    expect(auth.isAuthenticated()).toBe(true);

    vi.advanceTimersByTime(1000);
    expect(auth.user()).toBeNull();
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
  });

  it('uses a successful login response to establish a staff session', () => {
    const auth = TestBed.inject(AuthService);
    const input = { email: 'staff@example.test', password: 'FixturePassword1' };
    const response = authFixture(['StoreManager']);
    auth.login(input).subscribe();
    const request = http.expectOne({ method: 'POST', url: environment.apiBaseUrl + '/auth/login' });
    expect(request.request.body).toEqual(input);
    request.flush(response);

    expect(auth.hasStaffAccess()).toBe(true);
    expect(auth.hasAdministratorAccess()).toBe(false);
    expect(auth.hasCustomerAccess()).toBe(false);
    expect(JSON.parse(sessionStorage.getItem(SESSION_KEY)!)).toEqual(response);
  });

  it('signs a newly registered customer in right away and stores only session metadata', () => {
    const auth = TestBed.inject(AuthService);
    const input = {
      firstName: 'Test',
      lastName: 'Customer',
      email: 'shopper@example.test',
      password: 'FixturePassword1',
      confirmPassword: 'FixturePassword1',
    };
    const response = authFixture();
    auth.register(input).subscribe();
    const request = http.expectOne({
      method: 'POST',
      url: environment.apiBaseUrl + '/auth/register',
    });
    expect(request.request.body).toEqual(input);
    request.flush({ ...response, password: input.password });

    expect(auth.user()?.email).toBe(response.email);
    expect(auth.hasCustomerAccess()).toBe(true);
    expect(JSON.parse(sessionStorage.getItem(SESSION_KEY)!)).toEqual(response);
  });

  it('clears memory and storage on logout and returns to the storefront', () => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture()));
    const auth = TestBed.inject(AuthService);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    auth.logout();
    expect(auth.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
    expect(navigate).toHaveBeenCalledWith('/', { replaceUrl: true });
  });
});
