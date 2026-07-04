import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { AuthService } from '../services/auth.service';

const isAdmin = (auth: AuthService): boolean => (auth.user()?.roles ?? []).includes('Admin');

export const adminGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const denied = () => router.createUrlTree(['/dashboard/search']);

  if (auth.user()) {
    return isAdmin(auth) ? true : denied();
  }

  return auth.me().pipe(
    map(() => (isAdmin(auth) ? true : denied())),
    catchError(() => of(router.createUrlTree(['/login']))),
  );
};
