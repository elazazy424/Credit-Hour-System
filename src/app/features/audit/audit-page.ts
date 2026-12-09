import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { AuditCourse, DegreeAudit } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { auditClass } from '../../shared/labels';
import { runRequest } from '../../shared/run';

/** Progress against the study plan: hours, GPA, and every mandatory and elective course. */
@Component({
  selector: 'app-audit-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'nav.audit' | t }}</h1>
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

    @if (audit(); as a) {
      <section class="card">
        <div class="card-head">
          <h2>{{ a.programName }}</h2>
          <span class="chip" [class.good]="a.eligibleToGraduate">{{ (a.eligibleToGraduate ? 'audit.eligible' : 'audit.notYet') | t }}</span>
        </div>
        <div class="progress">
          <span>{{ 'audit.totalHours' | t: { earned: a.earnedCreditHours, required: a.requiredCreditHours } }}</span>
          <mat-progress-bar mode="determinate" [value]="percent(a.earnedCreditHours, a.requiredCreditHours)" />
        </div>
        <div class="progress">
          <span>{{ 'audit.electiveHours' | t: { earned: a.earnedElectiveHours, required: a.requiredElectiveHours } }}</span>
          <mat-progress-bar mode="determinate" [value]="percent(a.earnedElectiveHours, a.requiredElectiveHours)" />
        </div>
        @if (a.requirementGroups?.length) {
          <h3>{{ 'audit.groups' | t }}</h3>
          @for (g of a.requirementGroups; track g.name) {
            <div class="progress">
              <span>{{ g.name }} · {{ 'audit.groupHours' | t: { earned: g.earnedHours, required: g.requiredHours } }}
                @if (g.completed) { <mat-icon class="done" [attr.aria-label]="'audit.groupDone' | t">check_circle</mat-icon> }</span>
              <mat-progress-bar mode="determinate" [value]="percent(g.earnedHours, g.requiredHours)" />
            </div>
          }
        }
        <p>{{ 'audit.gpa' | t }} <strong class="ltr">{{ i18n.number(a.cumulativeGpa) }}</strong>&nbsp;<span class="muted">({{ 'audit.minimum' | t: { gpa: i18n.number(a.minimumGraduationGpa) } }})</span>
          · {{ 'audit.rating' | t }} <strong>{{ 'rating.' + a.rating | t }}</strong></p>
        <div class="progress">
          <span>{{ 'audit.semesters' | t: { studied: a.regularSemestersStudied, minimum: a.minimumRegularSemesters } }}</span>
          <mat-progress-bar mode="determinate" [value]="percent(a.regularSemestersStudied, a.minimumRegularSemesters)" />
          <span class="muted">{{ 'audit.studyPeriod' | t: { elapsed: a.regularSemestersElapsed, maximum: a.maximumRegularSemesters } }}</span>
        </div>
        @if (a.outstandingRequirements.length) {
          <h3>{{ 'audit.outstanding' | t }}</h3>
          <ul>@for (r of a.outstandingRequirements; track $index) { <li>{{ r }}</li> }</ul>
        }
      </section>

      <section class="card">
        <div class="card-head">
          <h2>{{ 'audit.honours' | t }}</h2>
          <span class="chip" [class.good]="a.honoursEligible">{{ (a.honoursEligible ? 'audit.honoursYes' : 'audit.honoursNo') | t }}</span>
        </div>
        <p class="muted">{{ 'audit.honoursRule' | t }}</p>
        @if (a.honoursNotes.length) {
          <ul>@for (n of a.honoursNotes; track $index) { <li>{{ n }}</li> }</ul>
        }
      </section>

      @for (group of [{ key: 'mandatory', courses: a.mandatoryCourses }, { key: 'elective', courses: a.electiveCourses }]; track group.key) {
        <h2 class="section-title">{{ 'audit.' + group.key | t }} · {{ done(group.courses) }}/{{ group.courses.length }}</h2>
        <section class="card">
          @for (c of group.courses; track c.courseCode) {
            <div class="course">
              <div class="grow">
                <strong dir="auto"><span class="ltr">{{ c.courseCode }}</span> · {{ c.courseTitle }}</strong>
                <span class="muted">{{ 'common.hoursCount' | t: { count: c.creditHours } }} · {{ 'audit.level' | t: { level: c.recommendedLevel } }}
                  @if (c.recommendedSemester) { · {{ 'audit.semesterN' | t: { semester: c.recommendedSemester } }} }
                  @if (c.requirementGroup) { · {{ c.requirementGroup }} }</span>
              </div>
              @if (c.letter) { <strong class="ltr">{{ c.letter }}</strong> }
              <span [class]="auditClass(c.status)">{{ 'auditStatus.' + c.status | t }}</span>
            </div>
          } @empty {
            <p class="muted">{{ 'audit.none' | t }}</p>
          }
        </section>
      }
    }
  `,
  styles: `
    .progress { display: flex; flex-direction: column; gap: 6px; margin: 12px 0; }
    h3 { font: var(--mat-sys-title-small); margin: 16px 0 4px; }
    ul { margin: 0; padding-inline-start: 20px; }
    .course { display: flex; align-items: center; gap: 12px; padding: 10px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .course:first-of-type { border-top: 0; }
    .grow { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
    .done { font-size: 18px; width: 18px; height: 18px; vertical-align: middle; color: #17602a; }
  `,
})
export class AuditPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  protected readonly i18n = inject(I18nService);
  protected readonly auditClass = auditClass;

  protected readonly busy = signal(false);
  protected readonly audit = signal<DegreeAudit | null>(null);

  constructor() {
    runRequest(this.busy, this.notify, this.api.degreeAudit(inject(AuthService).studentId()), (a) => this.audit.set(a));
  }

  protected percent(earned: number, required: number): number {
    return required ? Math.min(100, (earned / required) * 100) : 100;
  }

  protected done(courses: AuditCourse[]): number {
    return courses.filter((c) => c.status === 'Passed' || c.status === 'Transferred').length;
  }
}
