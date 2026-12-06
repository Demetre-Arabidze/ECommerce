import { HttpClient } from '@angular/common/http';
import { DestroyRef, DOCUMENT, Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { EMPTY, Observable, defer, map, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AuthResponseDto,
  AuthSession,
  CUSTOMER_ROLES,
  ChangePasswordDto,
  ChangePasswordResponseDto,
  LoginRequestDto,
  RegisterRequestDto,
  STAFF_ROLES,
  UpdateUserProfileDto,
  UserProfileDto,
  hasAnyRole,
} from './auth.models';
import { isGuestPage, loginDestination, requiresSession } from './auth-navigation';
import { SESSION_KEY, parseSession } from './auth-session';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly window = inject(DOCUMENT).defaultView;
  private readonly session = signal<AuthSession | null>(null);
  private readonly profileNames = signal<UpdateUserProfileDto | null>(null);
  private readonly profileUrl = environment.apiBaseUrl + '/users/me';
  private expiryTimer: number | undefined;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly displayFirstName = computed(
    () => this.profileNames()?.firstName ?? this.user()?.firstName,
  );
  readonly isAuthenticated = computed(() => this.user() !== null);
  readonly roles = computed(() => this.user()?.roles ?? []);
  readonly hasCustomerAccess = computed(() => hasAnyRole(this.roles(), CUSTOMER_ROLES));
  readonly hasStaffAccess = computed(() => hasAnyRole(this.roles(), STAFF_ROLES));
  readonly hasAdministratorAccess = computed(() => this.roles().includes('Admin'));

  constructor() {
    this.restoreSession();
    inject(DestroyRef).onDestroy(() => this.window?.clearTimeout(this.expiryTimer));
  }

  login(request: LoginRequestDto): Observable<void> {
    return this.authenticate('login', request);
  }

  register(request: RegisterRequestDto): Observable<void> {
    return this.authenticate('register', request);
  }

  getProfile(): Observable<UserProfileDto> {
    return this.profileRequest(() => this.http.get<UserProfileDto>(this.profileUrl));
  }

  updateProfile(request: UpdateUserProfileDto): Observable<UserProfileDto> {
    return this.profileRequest(() => this.http.put<UserProfileDto>(this.profileUrl, request));
  }

  changePassword(request: ChangePasswordDto): Observable<ChangePasswordResponseDto> {
    return defer(() => {
      const session = this.activeSession();
      if (!session) return EMPTY;
      return this.http.put<ChangePasswordResponseDto>(this.profileUrl + '/password', request).pipe(
        tap(() => {
          if (this.session() !== session) return;
          this.clearSession();
          this.redirectToLogin({ passwordChanged: true });
        }),
      );
    });
  }

  activeSession(): AuthSession | null {
    const session = this.session();
    if (session && session.expiresAt <= Date.now()) {
      this.clearSession();
      if (!this.router.currentNavigation() && requiresSession(this.router.url)) {
        this.redirectToLogin();
      }
      return null;
    }
    return session;
  }

  logout(): void {
    this.clearSession();
    void this.router.navigateByUrl('/', { replaceUrl: true });
  }

  handleAuthorizationFailure(sentSession: AuthSession, status: 401 | 403): void {
    if (this.session() !== sentSession) {
      return;
    }

    if (status === 401) {
      this.clearSession();
      if (!isGuestPage(this.router.url)) {
        this.redirectToLogin();
      }
    } else if (
      !isGuestPage(this.router.url) &&
      !this.router.isActive('/access-denied', {
        paths: 'exact',
        queryParams: 'ignored',
        fragment: 'ignored',
        matrixParams: 'ignored',
      })
    ) {
      void this.router.navigateByUrl('/access-denied', { replaceUrl: true });
    }
  }

  private authenticate(
    action: 'login' | 'register',
    request: LoginRequestDto | RegisterRequestDto,
  ): Observable<void> {
    return this.http
      .post<AuthResponseDto>(environment.apiBaseUrl + '/auth/' + action, request)
      .pipe(
        map((response) => {
          const session = parseSession(response);
          if (!session) {
            throw new Error('Invalid authentication response.');
          }

          this.useSession(session);
          this.persistSession(session);
        }),
      );
  }

  private profileRequest(request: () => Observable<UserProfileDto>): Observable<UserProfileDto> {
    return defer(() => {
      const session = this.activeSession();
      if (!session) return EMPTY;
      return request().pipe(
        tap((profile) => {
          if (this.activeSession() !== session || profile.id !== session.user.userId) return;
          const names = { firstName: profile.firstName, lastName: profile.lastName };
          const previous = this.profileNames() ?? session.user;
          if (names.firstName === previous.firstName && names.lastName === previous.lastName)
            return;
          // Keep this session's identity stable for cart, order and review request scopes.
          this.profileNames.set(names);
          this.persistSession(session, names);
        }),
      );
    });
  }

  private persistSession(session: AuthSession, names?: UpdateUserProfileDto): void {
    try {
      const stored: AuthResponseDto = {
        ...session.user,
        ...names,
        token: session.token,
        expiresAt: new Date(session.expiresAt).toISOString(),
      };
      this.window?.sessionStorage.setItem(SESSION_KEY, JSON.stringify(stored));
    } catch {
      // The current tab can still use the in-memory session.
    }
  }

  private restoreSession(): void {
    try {
      const stored = this.window?.sessionStorage.getItem(SESSION_KEY);
      if (stored == null) {
        return;
      }

      const session = parseSession(JSON.parse(stored) as unknown);
      if (session) {
        this.useSession(session);
        return;
      }
    } catch {
      // Storage can be unavailable or contain invalid JSON.
    }

    this.clearSession();
  }

  private useSession(session: AuthSession): void {
    this.window?.clearTimeout(this.expiryTimer);
    this.profileNames.set(null);
    this.session.set(session);
    this.scheduleExpiry(session);
  }

  private scheduleExpiry(session: AuthSession): void {
    const delay = Math.min(Math.max(0, session.expiresAt - Date.now()), 2_147_483_647);
    this.expiryTimer = this.window?.setTimeout(() => {
      if (this.session() === session && this.activeSession() === session) {
        this.scheduleExpiry(session);
      }
    }, delay);
  }

  private clearSession(): void {
    this.window?.clearTimeout(this.expiryTimer);
    this.session.set(null);
    this.profileNames.set(null);
    try {
      this.window?.sessionStorage.removeItem(SESSION_KEY);
    } catch {
      // In-memory state is already cleared.
    }
  }

  private redirectToLogin(state?: { passwordChanged: true }): void {
    void this.router.navigateByUrl(loginDestination(this.router, this.router.url), {
      replaceUrl: true,
      ...(state ? { state } : {}),
    });
  }
}
