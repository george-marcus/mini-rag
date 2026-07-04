import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, shareReplay, switchMap, throwError } from 'rxjs';
import { apiUrl, readCookie } from '../models/api';
import { SignalResponse } from '../models/models';
import { AuthService } from '../services/auth.service';

const CSRF_COOKIE = 'XSRF-TOKEN';
const CSRF_HEADER = 'X-CSRF-TOKEN';
const MUTATING = ['POST', 'PUT', 'PATCH', 'DELETE'];

const NO_REFRESH = ['auth/refresh-token', 'auth/login', 'auth/register'].map(apiUrl);

let refreshInFlight: Observable<SignalResponse> | null = null;

function withAuthHeaders<T>(req: HttpRequest<T>): HttpRequest<T> {
  let clone = req.clone({ withCredentials: true });
  if (MUTATING.includes(req.method.toUpperCase())) {
    const token = readCookie(CSRF_COOKIE);
    if (token) {
      clone = clone.clone({ setHeaders: { [CSRF_HEADER]: token } });
    }
  }
  return clone;
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const request = withAuthHeaders(req);

  return next(request).pipe(
    catchError((error: HttpErrorResponse) => {
      const canRefresh =
        error.status === 401 &&
        !NO_REFRESH.some((u) => req.url.startsWith(u)) &&
        !req.headers.has('X-Retried');

      if (!canRefresh) {
        return throwError(() => error);
      }

      if (!refreshInFlight) {
        refreshInFlight = auth.refresh().pipe(shareReplay(1));
      }

      return refreshInFlight.pipe(
        switchMap(() => {
          refreshInFlight = null;
          const retried = withAuthHeaders(req.clone({ setHeaders: { 'X-Retried': '1' } }));
          return next(retried);
        }),
        catchError((refreshError) => {
          refreshInFlight = null;
          auth.clear();
          void router.navigate(['/login']);
          return throwError(() => refreshError);
        }),
      );
    }),
  );
};
