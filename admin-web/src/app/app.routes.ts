import { Routes } from '@angular/router';
import { adminGuard, signedOutGuard, staffGuard } from './core/auth.guard';
import { Shell } from './layout/shell';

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
      // Catalog
      { path: 'faculties', loadComponent: () => import('./features/faculties/faculties-page').then((m) => m.FacultiesPage) },
      { path: 'departments', loadComponent: () => import('./features/departments/departments-page').then((m) => m.DepartmentsPage) },
      { path: 'programs', loadComponent: () => import('./features/programs/programs-page').then((m) => m.ProgramsPage) },
      { path: 'courses', loadComponent: () => import('./features/courses/courses-page').then((m) => m.CoursesPage) },
      // Scheduling
      { path: 'semesters', loadComponent: () => import('./features/semesters/semesters-page').then((m) => m.SemestersPage) },
      { path: 'rooms', loadComponent: () => import('./features/rooms/rooms-page').then((m) => m.RoomsPage) },
      { path: 'sections', loadComponent: () => import('./features/sections/sections-page').then((m) => m.SectionsPage) },
      { path: 'timetable', loadComponent: () => import('./features/timetable/timetable-page').then((m) => m.TimetablePage) },
      // People
      { path: 'students', loadComponent: () => import('./features/students/students-page').then((m) => m.StudentsPage) },
      { path: 'instructors', loadComponent: () => import('./features/instructors/instructors-page').then((m) => m.InstructorsPage) },
      // Academics and system
      { path: 'grades', loadComponent: () => import('./features/grades/grades-page').then((m) => m.GradesPage) },
      { path: 'users', canActivate: [adminGuard], loadComponent: () => import('./features/users/users-page').then((m) => m.UsersPage) },
      { path: 'audit', loadComponent: () => import('./features/audit/audit-page').then((m) => m.AuditPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
