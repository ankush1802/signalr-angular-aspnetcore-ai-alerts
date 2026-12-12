import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Auth } from './auth';

// A convenience, not the lock: the API still answers 403 to anyone who is not an Admin
export const adminGuard: CanActivateFn = () =>
  inject(Auth).isAdmin() || inject(Router).createUrlTree(['/login']);
