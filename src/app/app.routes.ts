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
      { path: '', pathMatch: 'full', title: 'Home · Students', loadComponent: () => import('./features/home/home-page').then((m) => m.HomePage) },
      { path: 'registration', title: 'Registration · Students', loadComponent: () => import('./features/registration/registration-page').then((m) => m.RegistrationPage) },
      { path: 'timetable', title: 'Timetable · Students', loadComponent: () => import('./features/timetable/timetable-page').then((m) => m.TimetablePage) },
      { path: 'transcript', title: 'Transcript · Students', loadComponent: () => import('./features/transcript/transcript-page').then((m) => m.TranscriptPage) },
      { path: 'degree-audit', title: 'Degree audit · Students', loadComponent: () => import('./features/audit/audit-page').then((m) => m.AuditPage) },
      { path: 'notifications', title: 'Notifications · Students', loadComponent: () => import('./features/notifications/notifications-page').then((m) => m.NotificationsPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
