import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { CUSTOMER_ROLES, STAFF_ROLES, AuthRole, hasAnyRole } from './auth.models';
import { loginDestination, postAuthDestination } from './auth-navigation';
import { AuthService } from './auth.service';

export const authenticationGuard: CanActivateFn = (_route, state) => {
  const session = inject(AuthService).activeSession();
  return session ? true : loginDestination(inject(Router), state.url);
};

export function requireRoles(roles: readonly AuthRole[]): CanActivateFn {
  return (_route, state) => {
    const router = inject(Router);
    const session = inject(AuthService).activeSession();
    if (!session) {
      return loginDestination(router, state.url);
    }
    return hasAnyRole(session.user.roles, roles) ? true : router.createUrlTree(['/access-denied']);
  };
}

export const customerGuard = requireRoles(CUSTOMER_ROLES);
export const staffGuard = requireRoles(STAFF_ROLES);

export const guestGuard: CanActivateFn = (route) => {
  const session = inject(AuthService).activeSession();
  return session
    ? postAuthDestination(inject(Router), session.user.roles, route.queryParamMap.get('returnUrl'))
    : true;
};
