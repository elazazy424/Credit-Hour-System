import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/** The admin portal is for staff (Admin and Registrar roles) only. */
export const staffGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  if (auth.isSignedIn() && auth.isStaff()) return true;
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** Signed-in staff skip the sign-in page. */
export const signedOutGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isSignedIn() && auth.isStaff() ? inject(Router).createUrlTree(['/']) : true;
};

/** Pages only the Admin role may open (user management); others go to the dashboard. */
export const adminGuard: CanActivateFn = () => (inject(AuthService).isAdmin() ? true : inject(Router).createUrlTree(['/']));
