// core/interceptors/auth.interceptor.ts
//
// Attaches "Authorization: Bearer <token>" to every outgoing request
// automatically, and logs the user out + redirects to /login on any
// 401 response (token missing, expired, or invalid) -- so a stale
// session doesn't leave the UI silently broken (data just never
// loading, as happened before this whole auth layer existed).

import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  const token = authService.token;
  const authReq = token
    ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : req;

  return next(authReq).pipe(
    catchError((err) => {
      if (err.status === 401) {
        authService.logout();
        router.navigate(['/login']);
      }
      return throwError(() => err);
    })
  );
};
