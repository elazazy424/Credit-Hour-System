import { Routes } from '@angular/router';
import { portalGuard, signedOutGuard } from './core/auth.guard';
import { LoginPage } from './features/login/login-page';
import { Shell } from './layout/shell';

export const routes: Routes = [
  { path: 'login', component: LoginPage, canActivate: [signedOutGuard], title: 'Sign in' },
  {
    path: '',
    component: Shell,
    canActivate: [portalGuard],
    children: [
      { path: '', pathMatch: 'full', title: 'Home · Teaching staff', loadComponent: () => import('./features/home/home-page').then((m) => m.HomePage) },
      { path: 'sections', title: 'My sections · Teaching staff', loadComponent: () => import('./features/sections/sections-page').then((m) => m.SectionsPage) },
      { path: 'sections/:id', title: 'Section · Teaching staff', loadComponent: () => import('./features/sections/section-page').then((m) => m.SectionPage) },
      { path: 'timetable', title: 'Timetable · Teaching staff', loadComponent: () => import('./features/timetable/timetable-page').then((m) => m.TimetablePage) },
      { path: 'advising', title: 'Advising · Teaching staff', loadComponent: () => import('./features/advising/advising-page').then((m) => m.AdvisingPage) },
      { path: 'approvals', title: 'Grade approvals · Teaching staff', loadComponent: () => import('./features/approvals/approvals-page').then((m) => m.ApprovalsPage) },
      { path: 'approvals/:id', title: 'Review grades · Teaching staff', loadComponent: () => import('./features/approvals/review-page').then((m) => m.ReviewPage) },
      { path: 'notifications', title: 'Notifications · Teaching staff', loadComponent: () => import('./features/notifications/notifications-page').then((m) => m.NotificationsPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
