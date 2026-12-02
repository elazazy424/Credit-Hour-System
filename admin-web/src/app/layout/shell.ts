import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, HostListener, OnInit, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatMenuModule } from '@angular/material/menu';
import { MatSelectModule } from '@angular/material/select';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { SemesterService } from '../core/semester.service';
import { I18nService, TranslatePipe } from '../i18n/i18n.service';
import { CommandPalette } from './command-palette';
import { NAVIGATION } from './navigation';

@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterOutlet, RouterLink, RouterLinkActive, MatSidenavModule, MatToolbarModule, MatListModule, MatIconModule,
    MatButtonModule, MatMenuModule, MatSelectModule, MatDividerModule, MatTooltipModule, TranslatePipe,
  ],
  template: `
    <mat-sidenav-container class="container">
      <mat-sidenav #drawer class="sidebar" [mode]="isSmall() ? 'over' : 'side'" [opened]="!isSmall()">
        <div class="brand"><mat-icon>school</mat-icon><span>{{ 'app.name' | t }}</span></div>
        <nav>
          @for (group of navigation(); track group.key) {
            <div class="group-title">{{ 'navGroups.' + group.key | t }}</div>
            <mat-nav-list>
              @for (item of group.items; track item.key) {
                <a mat-list-item [routerLink]="item.path" routerLinkActive #rla="routerLinkActive"
                   [routerLinkActiveOptions]="{ exact: item.path === '/' }" [activated]="rla.isActive"
                   (click)="isSmall() && drawer.close()">
                  <mat-icon matListItemIcon>{{ item.icon }}</mat-icon>
                  <span matListItemTitle>{{ 'nav.' + item.key | t }}</span>
                </a>
              }
            </mat-nav-list>
          }
        </nav>
      </mat-sidenav>

      <mat-sidenav-content>
        <mat-toolbar class="topbar">
          @if (isSmall()) {
            <button mat-icon-button (click)="drawer.toggle()" [attr.aria-label]="'shell.menu' | t"><mat-icon>menu</mat-icon></button>
          }
          <button mat-stroked-button class="search" (click)="openPalette()">
            <mat-icon>search</mat-icon>
            <span class="search-text">{{ 'shell.search' | t }}</span>
            <kbd>Ctrl K</kbd>
          </button>
          <span class="spacer"></span>

          <mat-select class="semester" [value]="semesters.selectedId()" (valueChange)="semesters.select($event)"
                      [aria-label]="'shell.semester' | t">
            @for (semester of semesters.semesters(); track semester.id) {
              <mat-option [value]="semester.id">{{ semester.name }}</mat-option>
            }
          </mat-select>

          <button mat-icon-button (click)="i18n.toggle()" [matTooltip]="'shell.otherLanguage' | t"
                  [attr.aria-label]="'shell.otherLanguage' | t">
            <mat-icon>translate</mat-icon>
          </button>

          <button mat-icon-button [matMenuTriggerFor]="userMenu" [attr.aria-label]="'shell.account' | t">
            <mat-icon>account_circle</mat-icon>
          </button>
          <mat-menu #userMenu="matMenu">
            <div class="user">
              <strong>{{ auth.user()?.displayName ?? auth.user()?.userName }}</strong>
              <span>{{ roles() }}</span>
            </div>
            <mat-divider />
            <button mat-menu-item (click)="auth.logout()"><mat-icon>logout</mat-icon>{{ 'shell.signOut' | t }}</button>
          </mat-menu>
        </mat-toolbar>

        <main class="content"><router-outlet /></main>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    .container { height: 100vh; }
    .sidebar { width: 248px; border-inline-end: 1px solid var(--mat-sys-outline-variant); background: var(--mat-sys-surface-container-low); }
    .brand { display: flex; align-items: center; gap: 10px; padding: 18px 20px 8px; font: var(--mat-sys-title-medium); }
    .brand mat-icon { color: var(--mat-sys-primary); }
    .group-title { padding: 14px 24px 2px; font: var(--mat-sys-label-small); color: var(--mat-sys-on-surface-variant); }
    mat-nav-list { padding-top: 0; --mat-list-list-item-one-line-container-height: 40px; }
    .topbar { position: sticky; top: 0; z-index: 2; gap: 8px; background: var(--mat-sys-surface);
              border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .search { min-width: 260px; justify-content: flex-start; color: var(--mat-sys-on-surface-variant); }
    .search-text { margin-inline-end: 24px; }
    kbd { font: var(--mat-sys-label-small); border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; padding: 1px 5px; }
    .spacer { flex: 1; }
    .semester { width: 160px; font: var(--mat-sys-body-medium); }
    .user { display: flex; flex-direction: column; padding: 8px 16px; font: var(--mat-sys-body-medium); }
    .user span { color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-small); }
    .content { padding: 24px; max-width: 1400px; }
    @media (max-width: 720px) { .search { min-width: 0; } .search-text, kbd { display: none; } .content { padding: 16px; } }
  `,
})
export class Shell implements OnInit {
  protected readonly auth = inject(AuthService);
  protected readonly semesters = inject(SemesterService);
  protected readonly i18n = inject(I18nService);
  private readonly dialog = inject(MatDialog);

  protected readonly isSmall = toSignal(inject(BreakpointObserver).observe('(max-width: 960px)').pipe(map((r) => r.matches)), { initialValue: false });
  protected readonly navigation = computed(() =>
    NAVIGATION.map((group) => ({ ...group, items: group.items.filter((item) => !item.adminOnly || this.auth.isAdmin()) })),
  );
  protected readonly roles = computed(() => (this.auth.user()?.roles ?? []).map((r) => this.i18n.t('roles.' + r)).join(', '));

  ngOnInit(): void {
    this.semesters.load();
  }

  @HostListener('document:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      this.openPalette();
    }
  }

  openPalette(): void {
    if (this.dialog.openDialogs.some((d) => d.componentInstance instanceof CommandPalette)) return;
    // No opening animation, so the search box has focus at once and the first keystrokes aren't lost.
    this.dialog.open(CommandPalette, {
      width: '560px', maxWidth: '92vw', position: { top: '12vh' }, autoFocus: 'first-tabbable', enterAnimationDuration: 0,
    });
  }
}
