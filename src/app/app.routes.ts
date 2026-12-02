import { Routes } from '@angular/router';
import { signedOutGuard, staffGuard } from './core/auth.guard';
import { ALL_NAV_ITEMS } from './layout/navigation';
import { Shell } from './layout/shell';

const comingSoon = ALL_NAV_ITEMS.filter((item) => !item.ready).map((item) => ({
  path: item.path.slice(1),
  loadComponent: () => import('./shared/coming-soon').then((m) => m.ComingSoon),
}));

export const routes: Routes = [
  {
    path: 'login',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/login/login-page').then((m) => m.LoginPage),
  },
  {
    path: '',
    component: Shell,
    canActivate: [staffGuard],
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./features/dashboard/dashboard-page').then((m) => m.DashboardPage) },
      { path: 'courses', loadComponent: () => import('./features/courses/courses-page').then((m) => m.CoursesPage) },
      { path: 'students', loadComponent: () => import('./features/students/students-page').then((m) => m.StudentsPage) },
      ...comingSoon,
    ],
  },
  { path: '**', redirectTo: '' },
];
