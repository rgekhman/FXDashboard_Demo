// core/guards/role.guard.ts
//
// Restricts a route to a specific role, set via that route's
// `data: { requiredRole: 'Editor' }`. A Viewer hitting an Editor-only
// route gets redirected to /active-zones (the one page they CAN see)
// rather than shown an error -- matches the backend's own 403
// behavior conceptually, just handled gracefully client-side too.
// This is a UX convenience, not the real security boundary -- the API
// enforces the actual authorization regardless of what this guard does.

import { CanActivateFn, Router } from '@angular/router';
import { inject } from '@angular/core';
import { AuthService } from '../services/auth.service';

export const roleGuard: CanActivateFn = (route) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  const requiredRole = route.data['requiredRole'] as string | undefined;
  if (!requiredRole || authService.currentRole === requiredRole) return true;

  router.navigate(['/active-zones']);
  return false;
};
