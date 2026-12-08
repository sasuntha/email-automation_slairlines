import { inject, Injectable, signal } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';

@Injectable({ providedIn: 'root' })
export class Auth {
  readonly role = signal('Administrator');
  readonly user = signal('admin@localhost');
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(Auth);
  const headers = req.headers
    .set('X-Dev-Role', auth.role())
    .set('X-Dev-User', auth.user());
  return next(req.clone({ headers }));
};
