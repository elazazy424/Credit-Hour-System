import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { GradeSheet } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { commentDialog } from '../../shared/comment-dialog';
import { confirmAction } from '../../shared/confirm-dialog';
import { gradeStatusClass } from '../../shared/labels';
import { runRequest } from '../../shared/run';
import { limitsText, partsOf } from '../sections/grades-panel';

/** A department head reviews a submitted grade sheet: approve it for the registrar, or return it with a comment. */
@Component({
  selector: 'app-review-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <a mat-button routerLink="/approvals" class="back"><mat-icon>arrow_back</mat-icon>{{ 'nav.approvals' | t }}</a>
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

    @if (sheet(); as sh) {
      <div class="page-header">
        <h1 class="page-title"><span dir="auto"><span class="ltr">{{ sh.courseCode }}</span> · {{ sh.courseTitle }}</span></h1>
        <span [class]="gradeStatusClass(sh.status)">{{ 'gradeStatus.' + sh.status | t }}</span>
      </div>
      <p class="muted">{{ sh.semesterName }} · {{ 'common.section' | t }} <span class="ltr">{{ sh.sectionCode }}</span> · {{ limits() }}</p>

      <div class="stats">
        <div class="stat"><span>{{ 'approvals.students' | t }}</span><strong>{{ sh.entries.length }}</strong></div>
        <div class="stat"><span>{{ 'approvals.average' | t }}</span><strong class="ltr">{{ average() }}</strong></div>
        <div class="stat"><span>{{ 'approvals.failing' | t }}</span><strong>{{ failing() }}</strong></div>
      </div>

      <section class="card">
        <table class="mini-table">
          <thead><tr>
            <th>{{ 'grades.student' | t }}</th>
            @for (p of parts(); track p.key) { <th class="num part">{{ 'grades.' + p.key | t }}</th> }
            <th class="num">{{ 'grades.total' | t }}</th><th class="num">{{ 'grades.letter' | t }}</th>
          </tr></thead>
          <tbody>
            @for (e of sh.entries; track e.enrollmentId) {
              <tr>
                <td>
                  {{ e.studentName }}
                  @if (e.absenceExcused) { <span class="chip warn">{{ 'grades.excused' | t }}</span> }
                  @else if (e.examBarred) { <span class="chip bad">{{ 'attendance.barred' | t }}</span> }
                  @if (e.gradeCap) { <span class="chip">{{ 'grades.cap' | t: { cap: e.gradeCap } }}</span> }
                  @if (e.missedFinalExcused) { <span class="chip warn">{{ 'grades.incomplete' | t }}</span> }
                </td>
                @for (p of parts(); track p.key) { <td class="num ltr part">{{ e[p.key] ?? '—' }}</td> }
                <td class="num ltr"><strong>{{ e.total ?? '—' }}</strong></td>
                <td class="num ltr">{{ e.letter ?? '—' }}</td>
              </tr>
            }
          </tbody>
        </table>
      </section>

      @if (sh.status === 'Submitted') {
        <div class="card-actions">
          <button mat-stroked-button (click)="returnSheet(sh)" [disabled]="busy()">{{ 'approvals.return' | t }}</button>
          <button mat-flat-button (click)="approve(sh)" [disabled]="busy()">{{ 'approvals.approve' | t }}</button>
        </div>
      }
    }
  `,
  styles: `
    .back { margin: -8px 0 8px; }
    :host-context([dir='rtl']) .back mat-icon { transform: scaleX(-1); }
    .page-header { margin-bottom: 4px; }
    /* Phones show the total and grade; the parts appear from tablet width up. */
    .part { display: none; }
    @media (min-width: 600px) { .part { display: table-cell; } }
  `,
})
export class ReviewPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly dialog = inject(MatDialog);
  private readonly i18n = inject(I18nService);
  protected readonly gradeStatusClass = gradeStatusClass;

  /** From the route (approvals/:id), the section id. */
  readonly id = input.required<string>();

  protected readonly busy = signal(false);
  protected readonly sheet = signal<GradeSheet | null>(null);
  protected readonly parts = computed(() => {
    const sheet = this.sheet();
    return sheet ? partsOf(sheet.limits) : [];
  });
  protected readonly limits = computed(() => limitsText(this.parts(), (key) => this.i18n.t(key)));

  protected readonly average = computed(() => {
    const totals = (this.sheet()?.entries ?? []).map((e) => e.total).filter((t): t is number => t !== null);
    return totals.length ? this.i18n.number(totals.reduce((a, b) => a + b, 0) / totals.length, 1) : '—';
  });
  protected readonly failing = computed(() => (this.sheet()?.entries ?? []).filter((e) => e.letter === 'F').length);

  constructor() {
    effect(() => {
      const id = Number(this.id());
      runRequest(this.busy, this.notify, this.api.grades(id), (sheet) =>
        this.sheet.set({ ...sheet, entries: [...sheet.entries].sort((a, b) => a.studentName.localeCompare(b.studentName)) }),
      );
    });
  }

  protected approve(sheet: GradeSheet): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('approvals.approveTitle', { code: sheet.courseCode }),
      message: this.i18n.t('approvals.approveMessage'),
      confirm: this.i18n.t('approvals.approve'),
    })
      .pipe(filter(Boolean))
      .subscribe(() =>
        runRequest(this.busy, this.notify, this.api.approveGrades(sheet.sectionId), (s) => {
          this.sheet.set({ ...sheet, status: s.status });
          this.notify.success(this.i18n.t('approvals.approved', { code: sheet.courseCode }));
        }),
      );
  }

  protected returnSheet(sheet: GradeSheet): void {
    commentDialog(this.dialog, {
      title: this.i18n.t('approvals.returnTitle', { code: sheet.courseCode }),
      label: this.i18n.t('approvals.comment'),
      confirm: this.i18n.t('approvals.return'),
      minLength: 3,
    })
      .pipe(filter((c): c is string => !!c))
      .subscribe((comment) =>
        runRequest(this.busy, this.notify, this.api.returnGrades(sheet.sectionId, comment), (s) => {
          this.sheet.set({ ...sheet, status: s.status });
          this.notify.success(this.i18n.t('approvals.returned', { code: sheet.courseCode }));
        }),
      );
  }
}
