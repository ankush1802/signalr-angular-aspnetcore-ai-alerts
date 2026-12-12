import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { Auth } from './auth';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(Auth);
  if (req.url.includes('/auth/')) return next(req);

  const withToken = (token?: string) =>
    req.clone({ setHeaders: { Authorization: `Bearer ${token}` } });

  return next(withToken(auth.tokens()?.accessToken)).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401 || !auth.tokens()) return throwError(() => error);

      // The access token expired: get new tokens once, then send the request again
      return auth.refresh().pipe(
        switchMap((tokens) => next(withToken(tokens.accessToken))),
        catchError((refreshError) => {
          auth.logout();
          return throwError(() => refreshError);
        }),
      );
    }),
  );
};
