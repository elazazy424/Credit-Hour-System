import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { GRADE_STATUSES, GradeCorrectionRequest, GradeEntry, GradeSheet, GradeStatus, Section } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { matches, runRequest } from '../../shared/run';
import { GradeCorrectionData, GradeCorrectionDialog, ReturnGradesDialog } from './grade-dialogs';

@Component({
  selector: 'app-grades-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, MatButtonModule, MatButtonToggleModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule,
    MatSidenavModule, MatTableModule, MatTooltipModule, TranslatePipe,
  ],
  templateUrl: './grades-page.html',
  styles: `
    .status-filter { margin-bottom: 12px; }
    .barred { color: var(--mat-sys-error); }
    .letter { font-weight: 600; white-space: nowrap; }
    .cap { margin-inline-start: 4px; font: var(--mat-sys-label-small); color: var(--mat-sys-on-surface-variant); }
    .sheet-actions { display: flex; gap: 8px; flex-wrap: wrap; margin: 8px 0 16px; }
  `,
})
export class GradesPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18nService);
  protected readonly semesters = inject(SemesterService);

  /** ?edit=12 opens that section's grade sheet (linked from sections and the dashboard). */
  readonly edit = input<string>();

  protected readonly statuses = GRADE_STATUSES;
  protected readonly columns = ['course', 'code', 'students', 'status'];
  protected readonly sections = signal<Section[]>([]);
  protected readonly loading = signal(false);
  protected readonly failed = signal(false);
  /** Starts on the grades the registrar acts on. */
  protected readonly status = signal<GradeStatus | null>('Approved');
  protected readonly search = signal('');
  protected readonly counts = computed(() => {
    const counts = new Map<GradeStatus, number>();
    for (const s of this.sections()) counts.set(s.gradeStatus, (counts.get(s.gradeStatus) ?? 0) + 1);
    return counts;
  });
  protected readonly rows = computed(() =>
    this.sections()
      .filter((s) => (this.status() === null || s.gradeStatus === this.status()) && matches(this.search(), s.courseCode, s.courseTitle))
      .sort((a, b) => a.courseCode.localeCompare(b.courseCode) || a.code.localeCompare(b.code)),
  );

  protected readonly panelOpen = signal(false);
  protected readonly sheet = signal<GradeSheet | null>(null);
  protected readonly selectedId = signal<number | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    effect(() => {
      const semesterId = this.semesters.selectedId();
      untracked(() => this.load(semesterId));
    });
    effect(() => {
      const id = Number(this.edit());
      if (id) untracked(() => this.open(id));
    });
  }

  protected open(sectionId: number): void {
    this.selectedId.set(sectionId);
    this.sheet.set(null);
    this.panelOpen.set(true);
    this.api.gradeSheet(sectionId).subscribe({ next: (s) => this.sheet.set(s), error: (e: unknown) => this.notify.error(e) });
  }

  protected close(): void {
    this.panelOpen.set(false);
    this.selectedId.set(null);
    if (this.edit()) void this.router.navigate([], { queryParams: { edit: null }, queryParamsHandling: 'merge' });
  }

  protected publish(): void {
    const sheet = this.sheet();
    if (!sheet) return;
    const section = `${sheet.courseCode}/${sheet.sectionCode}`;
    confirmAction(this.dialog, {
      title: this.i18n.t('dashboard.publishConfirm.title'),
      message: this.i18n.t('dashboard.publishConfirm.message', { section, count: sheet.entries.length }),
      confirm: this.i18n.t('dashboard.publish'),
    })
      .pipe(filter((ok) => ok === true))
      .subscribe(() =>
        runRequest(this.busy, this.notify, this.api.publishGrades(sheet.sectionId), (updated) => {
          this.notify.success(this.i18n.t('dashboard.published', { section }));
          this.sheet.set(updated);
          this.load(this.semesters.selectedId());
        }),
      );
  }

  protected returnToInstructor(): void {
    const sheet = this.sheet();
    if (!sheet) return;
    this.dialog
      .open<ReturnGradesDialog, string, string>(ReturnGradesDialog, { data: `${sheet.courseCode}/${sheet.sectionCode}`, width: '460px' })
      .afterClosed()
      .pipe(filter((comment): comment is string => !!comment))
      .subscribe((comment) =>
        runRequest(this.busy, this.notify, this.api.returnGrades(sheet.sectionId, comment), (updated) => {
          this.notify.success(this.i18n.t('grades.returned'));
          this.sheet.set(updated);
          this.load(this.semesters.selectedId());
        }),
      );
  }

  protected correct(entry: GradeEntry): void {
    const sheet = this.sheet();
    if (!sheet) return;
    this.dialog
      .open<GradeCorrectionDialog, GradeCorrectionData, GradeCorrectionRequest>(GradeCorrectionDialog, {
        data: { entry, limits: sheet.limits },
        width: '480px',
      })
      .afterClosed()
      .pipe(
        filter((request): request is GradeCorrectionRequest => !!request),
        switchMap((request) => {
          this.busy.set(true);
          return this.api.correctGrade(entry.enrollmentId, request);
        }),
      )
      .subscribe({
        next: (updated) => {
          this.busy.set(false);
          this.notify.success(this.i18n.t('grades.corrected', { letter: updated.letter ?? '—' }));
          this.sheet.set({ ...sheet, entries: sheet.entries.map((e) => (e.enrollmentId === updated.enrollmentId ? updated : e)) });
        },
        error: (e: unknown) => {
          this.busy.set(false);
          this.notify.error(e);
        },
      });
  }

  /** "Midterm 20 · Coursework 20 · Final 60" for this course. */
  protected limitsText(sheet: GradeSheet): string {
    const l = sheet.limits;
    const parts: [string, number | null][] = [
      ['grades.midterm', l.midterm], ['grades.coursework', l.coursework], ['grades.practicalExam', l.practicalExam], ['grades.final', l.final],
    ];
    return parts.filter(([, max]) => max !== null).map(([key, max]) => `${this.i18n.t(key)} ${max}`).join(' · ');
  }

  protected mark(value: number | null): string {
    return value === null ? '—' : this.i18n.number(value, value % 1 ? 1 : 0);
  }

  private load(semesterId: number | null): void {
    this.sections.set([]);
    if (!semesterId) return;
    this.loading.set(true);
    this.failed.set(false);
    this.api.allSections(semesterId).subscribe({
      next: (s) => {
        this.sections.set(s);
        this.loading.set(false);
      },
      error: (e: unknown) => {
        this.loading.set(false);
        this.failed.set(true);
        this.notify.error(e);
      },
    });
  }
}
