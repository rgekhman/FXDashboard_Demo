// core/guards/auth.guard.ts
// Blocks any route from loading unless the user is logged in.

import { CanActivateFn, Router } from '@angular/router';
import { inject } from '@angular/core';
import { AuthService } from '../services/auth.service';

export const authGuard: CanActivateFn = () => {
  const authService = inject(AuthService);
  const router = inject(Router);

  if (authService.isAuthenticated) return true;

  router.navigate(['/login']);
  return false;
};
