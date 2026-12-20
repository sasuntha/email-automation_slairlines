import { inject, Injectable, isDevMode, signal } from '@angular/core';
import { HttpClient, HttpInterceptorFn } from '@angular/common/http';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class Auth {
  readonly role = signal('Administrator');
  readonly user = signal('admin@localhost');
}

export const administratorOnly: CanActivateFn = () => {
  const auth = inject(Auth);
  const denied = inject(Router).parseUrl('/access-required');
  return inject(HttpClient).get<{ name: string, role: string }>('/api/admin/session').pipe(
    map(session => {
      if (session.role !== 'Administrator') return denied;
      auth.user.set(session.name || 'Administrator');
      return true;
    }),
    catchError(() => of(denied)),
  );
};

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isDevMode() || !req.url.startsWith('/api/')) return next(req);

  const auth = inject(Auth);
  const headers = req.headers
    .set('X-Dev-Role', auth.role())
    .set('X-Dev-User', auth.user());
  return next(req.clone({ headers }));
};
