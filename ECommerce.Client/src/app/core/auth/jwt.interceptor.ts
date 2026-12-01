import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { DOCUMENT, inject } from '@angular/core';
import { tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from './auth.service';

export function acceptsBearerToken(
  requestUrl: string,
  apiBaseUrl: string,
  documentUrl: string,
): boolean {
  try {
    const request = new URL(requestUrl, documentUrl);
    const api = new URL(apiBaseUrl, documentUrl);
    const basePath = api.pathname.replace(/\/+$/, '');

    if (
      request.origin !== api.origin ||
      request.username ||
      request.password ||
      !['http:', 'https:'].includes(request.protocol) ||
      /%(?:2f|5c|25|00)/i.test(request.pathname)
    ) {
      return false;
    }

    const path = decodeURIComponent(request.pathname).replace(/\/+$/, '');
    if (path !== basePath && !path.startsWith(basePath + '/')) {
      return false;
    }

    const endpoint = path.slice(basePath.length).toLowerCase();
    return endpoint !== '/auth/login' && endpoint !== '/auth/register';
  } catch {
    return false;
  }
}

export const jwtInterceptor: HttpInterceptorFn = (request, next) => {
  const baseUri = inject(DOCUMENT).baseURI;
  if (
    request.headers.has('Authorization') ||
    !acceptsBearerToken(request.url, environment.apiBaseUrl, baseUri)
  ) {
    return next(request);
  }

  const auth = inject(AuthService);
  const session = auth.activeSession();
  if (!session) {
    return next(request);
  }

  return next(
    request.clone({
      setHeaders: { Authorization: 'Bearer ' + session.token },
      redirect: 'error',
    }),
  ).pipe(
    tap({
      error: (error: unknown) => {
        if (error instanceof HttpErrorResponse && (error.status === 401 || error.status === 403)) {
          auth.handleAuthorizationFailure(session, error.status);
        }
      },
    }),
  );
};
