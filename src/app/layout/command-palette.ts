import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, forkJoin, map, of, switchMap, tap } from 'rxjs';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { I18nService, TranslatePipe } from '../i18n/i18n.service';
import { ALL_NAV_ITEMS } from './navigation';

interface PaletteResult {
  icon: string;
  label: string;
  hint: string;
  url: string;
  queryParams?: Record<string, string | number>;
}

/** Ctrl+K: jump to a page, a student or a course by typing. */
@Component({
  selector: 'app-command-palette',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <div class="palette" (keydown)="onKeydown($event)">
      <div class="input-row">
        <mat-icon>search</mat-icon>
        <input #box [value]="term()" (input)="term.set(box.value)" [placeholder]="'palette.placeholder' | t"
               [attr.aria-label]="'shell.search' | t" role="combobox" aria-controls="palette-results"
               [attr.aria-activedescendant]="results().length ? 'palette-' + active() : null" />
      </div>
      @if (loading()) {
        <mat-progress-bar mode="indeterminate" />
      }
      <ul id="palette-results" role="listbox">
        @for (result of results(); track result.url + result.label; let i = $index) {
          <li [id]="'palette-' + i" role="option" [attr.aria-selected]="i === active()" [class.active]="i === active()"
              (mouseenter)="active.set(i)" (click)="go(result)">
            <mat-icon>{{ result.icon }}</mat-icon>
            <span class="label">{{ result.label }}</span>
            <span class="hint">{{ result.hint }}</span>
          </li>
        } @empty {
          <li class="empty">{{ (term().trim().length < 2 ? 'palette.typeMore' : 'palette.noResults') | t }}</li>
        }
      </ul>
      <div class="footer">{{ 'palette.footer' | t }}</div>
    </div>
  `,
  styles: `
    .palette { display: flex; flex-direction: column; }
    .input-row { display: flex; align-items: center; gap: 10px; padding: 14px 18px; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .input-row input { flex: 1; border: 0; outline: 0; background: transparent; color: var(--mat-sys-on-surface); font: var(--mat-sys-body-large); }
    ul { list-style: none; margin: 0; padding: 6px; max-height: 360px; overflow-y: auto; }
    li { display: flex; align-items: center; gap: 12px; padding: 8px 12px; border-radius: 8px; cursor: pointer; }
    li.active { background: var(--mat-sys-secondary-container); color: var(--mat-sys-on-secondary-container); }
    .label { flex: 1; font: var(--mat-sys-body-medium); }
    .hint { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .empty { cursor: default; color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-medium); }
    .footer { padding: 8px 18px; border-top: 1px solid var(--mat-sys-outline-variant); font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
  `,
})
export class CommandPalette {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly i18n = inject(I18nService);
  private readonly dialogRef = inject(MatDialogRef<CommandPalette>);

  protected readonly term = signal('');
  protected readonly active = signal(0);
  protected readonly loading = signal(false);
  private readonly records = signal<PaletteResult[]>([]);

  private readonly pages = computed<PaletteResult[]>(() => {
    const term = this.term().trim().toLowerCase();
    if (!term) return [];
    return ALL_NAV_ITEMS.filter((item) => !item.adminOnly || this.auth.isAdmin())
      .map((item) => ({ icon: item.icon, label: this.i18n.t('nav.' + item.key), hint: this.i18n.t('palette.page'), url: item.path }))
      .filter((page) => page.label.toLowerCase().includes(term));
  });

  protected readonly results = computed(() => [...this.pages(), ...this.records()]);

  constructor() {
    toObservable(this.term)
      .pipe(
        map((term) => term.trim()),
        debounceTime(250),
        distinctUntilChanged(),
        tap(() => this.active.set(0)),
        switchMap((term) => {
          if (term.length < 2) return of([]);
          this.loading.set(true);
          return forkJoin({
            students: this.api.students({ search: term, page: 1, pageSize: 5 }).pipe(map((r) => r.items), catchError(() => of([]))),
            courses: this.api.courses({ search: term, page: 1, pageSize: 5 }).pipe(map((r) => r.items), catchError(() => of([]))),
          }).pipe(
            map(({ students, courses }) => [
              ...students.map((s) => ({ icon: 'person', label: `${s.fullName}`, hint: `${s.studentNumber} · ${this.i18n.t('palette.student')}`, url: '/students', queryParams: { edit: s.id } })),
              ...courses.map((c) => ({ icon: 'library_books', label: `${c.code} — ${c.title}`, hint: this.i18n.t('palette.course'), url: '/courses', queryParams: { edit: c.id } })),
            ]),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((records) => {
        this.loading.set(false);
        this.records.set(records);
      });
  }

  protected onKeydown(event: KeyboardEvent): void {
    const count = this.results().length;
    if (event.key === 'ArrowDown' && count) {
      event.preventDefault();
      this.active.set((this.active() + 1) % count);
    } else if (event.key === 'ArrowUp' && count) {
      event.preventDefault();
      this.active.set((this.active() - 1 + count) % count);
    } else if (event.key === 'Enter' && count) {
      event.preventDefault();
      this.go(this.results()[this.active()]);
    }
  }

  protected go(result: PaletteResult): void {
    this.dialogRef.close();
    void this.router.navigate([result.url], { queryParams: result.queryParams });
  }
}
