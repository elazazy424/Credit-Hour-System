import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatBadgeModule } from '@angular/material/badge';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { SemesterService } from '../core/semester.service';
import { StudentService } from '../core/student.service';
import { I18nService, TranslatePipe } from '../i18n/i18n.service';

/** Main sections; the first five also make up the bottom bar on phones. */
const NAVIGATION = [
  { key: 'home', path: '/', icon: 'home' },
  { key: 'registration', path: '/registration', icon: 'how_to_reg' },
  { key: 'timetable', path: '/timetable', icon: 'calendar_view_week' },
  { key: 'transcript', path: '/transcript', icon: 'description' },
  { key: 'audit', path: '/degree-audit', icon: 'checklist' },
] as const;

/**
 * Mobile-first frame: on phones a top bar and a bottom navigation bar; from tablet width up a sidebar.
 * The semester picker in the top bar drives the registration, timetable and home pages.
 */
@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterOutlet, RouterLink, RouterLinkActive, MatIconModule, MatButtonModule, MatMenuModule, MatSelectModule,
    MatDividerModule, MatTooltipModule, MatBadgeModule, TranslatePipe,
  ],
  template: `
    <div class="frame" [class.wide]="wide()">
      @if (wide()) {
        <aside class="sidebar">
          <div class="brand"><mat-icon>backpack</mat-icon><span>{{ 'app.name' | t }}</span></div>
          <nav>
            @for (item of navigation; track item.key) {
              <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: item.path === '/' }">
                <mat-icon>{{ item.icon }}</mat-icon><span>{{ 'nav.' + item.key | t }}</span>
              </a>
            }
            <a routerLink="/notifications" routerLinkActive="active">
              <mat-icon>notifications</mat-icon><span>{{ 'nav.notifications' | t }}</span>
              @if (student.unreadCount()) { <span class="count">{{ student.unreadCount() }}</span> }
            </a>
          </nav>
        </aside>
      }

      <div class="main">
        <header class="topbar">
          @if (!wide()) {
            <mat-icon class="logo">backpack</mat-icon>
          }
          <mat-select class="semester" [value]="semesters.selectedId()" (valueChange)="semesters.select($event)"
                      [aria-label]="'shell.semester' | t">
            @for (semester of semesters.semesters(); track semester.id) {
              <mat-option [value]="semester.id">{{ semester.name }}</mat-option>
            }
          </mat-select>
          <span class="spacer"></span>

          @if (!wide()) {
            <a mat-icon-button routerLink="/notifications" [attr.aria-label]="'nav.notifications' | t">
              <mat-icon [matBadge]="student.unreadCount() || null" matBadgeSize="small" matBadgeColor="warn" aria-hidden="false">notifications</mat-icon>
            </a>
          }
          <button mat-icon-button (click)="i18n.toggle()" [matTooltip]="'shell.otherLanguage' | t" [attr.aria-label]="'shell.otherLanguage' | t">
            <mat-icon>translate</mat-icon>
          </button>
          <button mat-icon-button [matMenuTriggerFor]="userMenu" [attr.aria-label]="'shell.account' | t">
            <mat-icon>account_circle</mat-icon>
          </button>
          <mat-menu #userMenu="matMenu">
            <div class="user">
              <strong>{{ student.details()?.summary?.fullName ?? auth.user()?.displayName ?? auth.user()?.userName }}</strong>
              @if (student.details(); as d) {
                <span class="ltr">{{ d.summary.studentNumber }}</span>
                <span>{{ d.summary.programName }}</span>
                @if (d.summary.advisorName) { <span>{{ 'shell.advisor' | t }}: {{ d.summary.advisorName }}</span> }
              }
            </div>
            <mat-divider />
            <button mat-menu-item (click)="auth.logout()"><mat-icon>logout</mat-icon>{{ 'shell.signOut' | t }}</button>
          </mat-menu>
        </header>

        <main class="content"><router-outlet /></main>
      </div>

      @if (!wide()) {
        <nav class="bottom-nav">
          @for (item of navigation; track item.key) {
            <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: item.path === '/' }">
              <mat-icon>{{ item.icon }}</mat-icon><span>{{ 'navShort.' + item.key | t }}</span>
            </a>
          }
        </nav>
      }
    </div>
  `,
  styles: `
    :host { display: block; min-height: 100vh; background: var(--mat-sys-surface-container-lowest); }
    .frame { min-height: 100vh; }
    .frame.wide { display: grid; grid-template-columns: 240px 1fr; }
    .main { min-width: 0; display: flex; flex-direction: column; }

    .sidebar { position: sticky; top: 0; height: 100vh; border-inline-end: 1px solid var(--mat-sys-outline-variant);
               background: var(--mat-sys-surface-container-low); display: flex; flex-direction: column; }
    .brand { display: flex; align-items: center; gap: 10px; padding: 18px 20px; font: var(--mat-sys-title-medium); }
    .brand mat-icon { color: var(--mat-sys-primary); }
    .sidebar nav { display: flex; flex-direction: column; gap: 2px; padding: 8px 12px; }
    .sidebar a { display: flex; align-items: center; gap: 12px; padding: 10px 14px; border-radius: 24px;
                 color: var(--mat-sys-on-surface-variant); text-decoration: none; font: var(--mat-sys-label-large); }
    .sidebar a:hover { background: var(--mat-sys-surface-container-high); }
    .sidebar a.active { background: var(--mat-sys-secondary-container); color: var(--mat-sys-on-secondary-container); }
    .sidebar .count { margin-inline-start: auto; background: var(--mat-sys-error); color: var(--mat-sys-on-error);
                      border-radius: 10px; padding: 0 7px; font: var(--mat-sys-label-small); line-height: 18px; }

    .topbar { position: sticky; top: 0; z-index: 2; display: flex; align-items: center; gap: 4px; padding: 6px 8px 6px 12px;
              background: var(--mat-sys-surface); border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .logo { color: var(--mat-sys-primary); margin-inline-end: 8px; }
    .semester { width: auto; min-width: 140px; max-width: 220px; font: var(--mat-sys-title-small); }
    .spacer { flex: 1; }
    .user { display: flex; flex-direction: column; gap: 2px; padding: 8px 16px 12px; min-width: 200px; }
    .user span { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }

    .content { padding: 16px 16px 96px; max-width: 1100px; width: 100%; box-sizing: border-box; margin-inline: auto; }
    .wide .content { padding: 24px 32px 48px; }

    .bottom-nav { position: fixed; inset-inline: 0; bottom: 0; z-index: 3; display: grid; grid-template-columns: repeat(5, 1fr);
                  background: var(--mat-sys-surface-container); border-top: 1px solid var(--mat-sys-outline-variant);
                  padding-bottom: env(safe-area-inset-bottom); }
    .bottom-nav a { display: flex; flex-direction: column; align-items: center; gap: 2px; padding: 8px 2px 10px;
                    color: var(--mat-sys-on-surface-variant); text-decoration: none; font: var(--mat-sys-label-small); }
    .bottom-nav a mat-icon { padding: 2px 16px; border-radius: 16px; }
    .bottom-nav a.active { color: var(--mat-sys-on-surface); }
    .bottom-nav a.active mat-icon { background: var(--mat-sys-secondary-container); color: var(--mat-sys-on-secondary-container); }
  `,
})
export class Shell implements OnInit {
  protected readonly auth = inject(AuthService);
  protected readonly semesters = inject(SemesterService);
  protected readonly student = inject(StudentService);
  protected readonly i18n = inject(I18nService);
  protected readonly navigation = NAVIGATION;
  protected readonly wide = toSignal(inject(BreakpointObserver).observe('(min-width: 840px)').pipe(map((r) => r.matches)), {
    initialValue: false,
  });

  ngOnInit(): void {
    this.semesters.load();
    this.student.load();
  }
}
