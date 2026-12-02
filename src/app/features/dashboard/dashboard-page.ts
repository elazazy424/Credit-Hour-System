import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { Subject, catchError, filter, forkJoin, map, merge, of, switchMap, tap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Enrollment, Section } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';

type TaskKind = 'publish' | 'headApproval' | 'advisorApproval' | 'full';

interface Task {
  kind: TaskKind;
  title: string;
  detail: string;
  section?: Section;
  enrollment?: Enrollment;
}

interface DashboardData {
  sections: Section[];
  approvals: Enrollment[];
  approvalsTotal: number;
  atRisk: number;
  failed: boolean;
}

const EMPTY: DashboardData = { sections: [], approvals: [], approvalsTotal: 0, atRisk: 0, failed: false };

/** Home page: what needs staff attention now, for the semester chosen in the top bar. */
@Component({
  selector: 'app-dashboard-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  protected readonly i18n = inject(I18nService);
  protected readonly semesters = inject(SemesterService);

  private readonly reload$ = new Subject<void>();
  protected readonly loading = signal(true);
  protected readonly data = signal<DashboardData>(EMPTY);
  protected readonly publishing = signal<number | null>(null);

  protected readonly metrics = computed(() => {
    const { sections, approvalsTotal, atRisk } = this.data();
    const capacity = sections.reduce((sum, s) => sum + s.capacity, 0);
    const enrolled = sections.reduce((sum, s) => sum + s.enrolledCount, 0);
    return {
      toPublish: sections.filter((s) => s.gradeStatus === 'Approved').length,
      toApprove: sections.filter((s) => s.gradeStatus === 'Submitted').length,
      approvals: approvalsTotal,
      fillRate: capacity ? Math.round((enrolled / capacity) * 100) : null,
      atRisk,
    };
  });

  protected readonly tasks = computed<Task[]>(() => {
    const { sections, approvals } = this.data();
    const t = (key: string, params?: Record<string, string | number>) => this.i18n.t(key, params);
    const label = (s: Section) => `${s.courseCode} (${s.code}) — ${s.courseTitle}`;
    return [
      ...sections.filter((s) => s.gradeStatus === 'Approved')
        .map((s): Task => ({ kind: 'publish', section: s, title: label(s), detail: t('dashboard.task.publishDetail', { count: s.enrolledCount }) })),
      ...approvals.map((e): Task => ({
        kind: 'advisorApproval', enrollment: e, title: `${e.studentName} → ${e.courseCode} (${e.sectionCode})`,
        detail: t('dashboard.task.advisorDetail', { semester: e.semesterName }),
      })),
      ...sections.filter((s) => s.gradeStatus === 'Submitted')
        .map((s): Task => ({ kind: 'headApproval', section: s, title: label(s), detail: t('dashboard.task.headDetail') })),
      ...sections.filter((s) => s.enrolledCount >= s.capacity && s.capacity > 0)
        .map((s): Task => ({ kind: 'full', section: s, title: label(s), detail: t('dashboard.task.fullDetail', { capacity: s.capacity, waiting: s.waitlistCount }) })),
    ];
  });

  constructor() {
    const semesterId$ = toObservable(this.semesters.selectedId).pipe(filter((id): id is number => id !== null));
    merge(semesterId$, this.reload$.pipe(map(() => this.semesters.selectedId()!)))
      .pipe(
        tap(() => this.loading.set(true)),
        switchMap((semesterId) => this.load(semesterId)),
        takeUntilDestroyed(),
      )
      .subscribe((data) => {
        this.data.set(data);
        this.loading.set(false);
      });
  }

  private load(semesterId: number) {
    // Each part fails on its own, so one unavailable endpoint doesn't empty the whole page.
    return forkJoin({
      sections: this.api.sections({ semesterId, page: 1, pageSize: 100 }).pipe(map((r) => r.items), catchError(() => of(null))),
      approvals: this.api.pendingApprovals(100).pipe(map((r) => r.items), catchError(() => of(null))),
      probation: this.api.students({ standing: 'Probation', page: 1, pageSize: 1 }).pipe(map((r) => r.totalCount), catchError(() => of(0))),
      finalWarning: this.api.students({ standing: 'FinalWarning', page: 1, pageSize: 1 }).pipe(map((r) => r.totalCount), catchError(() => of(0))),
    }).pipe(
      map(({ sections, approvals, probation, finalWarning }): DashboardData => {
        const forSemester = (approvals ?? []).filter((e) => e.semesterId === semesterId);
        return {
          sections: sections ?? [],
          approvals: forSemester,
          approvalsTotal: forSemester.length,
          atRisk: probation + finalWarning,
          failed: sections === null || approvals === null,
        };
      }),
    );
  }

  protected refresh(): void {
    this.reload$.next();
  }

  protected publish(section: Section): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('dashboard.publishConfirm.title'),
      message: this.i18n.t('dashboard.publishConfirm.message', { section: `${section.courseCode} (${section.code})`, count: section.enrolledCount }),
      confirm: this.i18n.t('dashboard.publish'),
    })
      .pipe(
        filter((ok) => ok === true),
        tap(() => this.publishing.set(section.id)),
        switchMap(() => this.api.publishGrades(section.id)),
      )
      .subscribe({
        next: () => {
          this.publishing.set(null);
          this.notify.success(this.i18n.t('dashboard.published', { section: `${section.courseCode} (${section.code})` }));
          this.refresh();
        },
        error: (err: unknown) => {
          this.publishing.set(null);
          this.notify.error(err);
        },
      });
  }
}
