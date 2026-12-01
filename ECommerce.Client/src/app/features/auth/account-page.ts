import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subject, catchError, map, of, startWith, switchMap } from 'rxjs';
import { UserProfileDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ApiError, normalizeHttpError } from '../../core/http/api-error';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';

type ProfileState =
  | { readonly status: 'loading' }
  | { readonly status: 'loaded'; readonly profile: UserProfileDto }
  | { readonly status: 'error'; readonly error: ApiError };

@Component({
  selector: 'app-account-page',
  imports: [ContentState, PageHeading, RouterLink],
  template: `
    <app-page-heading title="Your account" />
    @let state = result();
    @switch (state.status) {
      @case ('loading') {
        <app-content-state kind="loading" title="Loading your profile…" />
      }
      @case ('loaded') {
        <dl class="profile">
          <div>
            <dt>Name</dt>
            <dd>{{ state.profile.firstName }} {{ state.profile.lastName }}</dd>
          </div>
          <div>
            <dt>Email</dt>
            <dd>{{ state.profile.email }}</dd>
          </div>
          @if (state.profile.roles.length) {
            <div>
              <dt>Roles</dt>
              <dd>{{ state.profile.roles.join(', ') }}</dd>
            </div>
          }
        </dl>
      }
      @case ('error') {
        <app-content-state
          kind="error"
          title="We couldn't load your profile."
          [description]="state.error.message"
        >
          <button class="button button--secondary" type="button" (click)="reload.next()">
            Try again
          </button>
        </app-content-state>
      }
    }
    <nav aria-label="Account destinations">
      @if (auth.hasCustomerAccess()) {
        <a class="button button--secondary" routerLink="/orders">Your orders</a>
      }
      @if (auth.hasStaffAccess()) {
        <a class="button button--secondary" routerLink="/staff/dashboard">Staff panel</a>
      }
      <button class="button button--secondary" type="button" (click)="auth.logout()">
        Sign out
      </button>
    </nav>
  `,
  styles: `
    :host {
      display: grid;
      max-width: 44rem;
      margin-inline: auto;
      gap: var(--space-6);
    }

    .profile {
      display: grid;
      gap: var(--space-4);
      margin: 0;
      padding: var(--space-6);
      border: 1px solid var(--color-border);
      border-radius: var(--radius-panel);
      background: var(--color-surface);
      overflow-wrap: anywhere;
    }

    dt {
      color: var(--color-muted);
      font-size: var(--font-size-small);
    }

    dd {
      margin: var(--space-1) 0 0;
      font-weight: 650;
    }

    nav {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-3);
    }
  `,
})
export class AccountPage {
  protected readonly auth = inject(AuthService);
  protected readonly reload = new Subject<void>();
  protected readonly result = toSignal(
    this.reload.pipe(
      startWith(undefined),
      switchMap(() =>
        this.auth.getProfile().pipe(
          map((profile): ProfileState => ({ status: 'loaded', profile })),
          catchError((error: unknown) =>
            of<ProfileState>({ status: 'error', error: normalizeHttpError(error) }),
          ),
          startWith({ status: 'loading' } as const),
        ),
      ),
    ),
    { requireSync: true },
  );
}
