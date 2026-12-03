import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/** Pages of the portal: only for a signed-in instructor or teaching assistant. Other accounts are sent to the sign-in page. */
export const portalGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  if (auth.isInstructor()) return true;
  if (auth.isSignedIn()) auth.logout();
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** The sign-in page: a signed-in instructor goes straight to Home. */
export const signedOutGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isInstructor() ? inject(Router).createUrlTree(['/']) : true;
};
