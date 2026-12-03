import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { filter } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { Enrollment, Student } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { commentDialog } from '../../shared/comment-dialog';
import { standingClass } from '../../shared/labels';
import { runRequest } from '../../shared/run';

/** The instructor as academic advisor: registrations waiting for approval, and the list of advisees. */
@Component({
  selector: 'app-advising-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatButtonToggleModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <div class="page-header">
      <h1 class="page-title">{{ 'nav.advising' | t }}</h1>
      <span class="spacer"></span>
      <mat-button-toggle-group [value]="view()" (change)="view.set($event.value)" hideSingleSelectionIndicator>
        <mat-button-toggle value="pending">{{ 'advising.pending' | t }} ({{ pending().length }})</mat-button-toggle>
        <mat-button-toggle value="advisees">{{ 'advising.advisees' | t }} ({{ advisees().length }})</mat-button-toggle>
      </mat-button-toggle-group>
    </div>
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

    @if (view() === 'pending') {
      @for (group of byStudent(); track group.studentId) {
        <section class="card">
          <div class="card-head">
            <strong>{{ group.studentName }} <span class="muted ltr">{{ group.studentNumber }}</span></strong>
            @if (group.student; as s) {
              <span class="muted">{{ 'common.gpa' | t }} <span class="ltr">{{ i18n.number(s.cumulativeGpa) }}</span> ·
                <span [class]="standingClass(s.standing)">{{ 'standing.' + s.standing | t }}</span></span>
            }
          </div>
          @for (e of group.items; track e.id) {
            <div class="request">
              <div class="grow">
                <strong dir="auto"><span class="ltr">{{ e.courseCode }}</span> · {{ e.courseTitle }}</strong>
                <span class="muted">{{ 'common.section' | t }} <span class="ltr">{{ e.sectionCode }}</span> ·
                  {{ 'common.hoursCount' | t: { count: e.creditHours } }} · {{ e.semesterName }}
                  @if (e.isRetake) { · {{ 'section.retake' | t }} }</span>
              </div>
              <div class="actions">
                <button mat-button class="reject" (click)="reject(e)" [disabled]="busy()">{{ 'advising.reject' | t }}</button>
                <button mat-flat-button (click)="approve(e)" [disabled]="busy()">{{ 'advising.approve' | t }}</button>
              </div>
            </div>
          }
        </section>
      } @empty {
        @if (!busy()) { <p class="muted">{{ 'advising.nonePending' | t }}</p> }
      }
    } @else {
      <section class="card">
        @for (s of advisees(); track s.id) {
          <div class="request">
            <div class="grow">
              <strong>{{ s.fullName }}</strong>
              <span class="muted"><span class="ltr">{{ s.studentNumber }}</span> · {{ s.programName }} ·
                {{ 'advising.hours' | t: { count: s.earnedCreditHours } }}</span>
            </div>
            <span class="ltr">{{ i18n.number(s.cumulativeGpa) }}</span>
            <span [class]="standingClass(s.standing)">{{ 'standing.' + s.standing | t }}</span>
          </div>
        } @empty {
          <p class="muted">{{ 'advising.noAdvisees' | t }}</p>
        }
      </section>
    }
  `,
  styles: `
    .request { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; padding: 10px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .card-head + .request { border-top: 0; }
    .request:first-child { border-top: 0; }
    .grow { flex: 1; min-width: 200px; display: flex; flex-direction: column; gap: 2px; }
    .actions { display: flex; gap: 8px; margin-inline-start: auto; }
    .reject { --mat-button-text-label-text-color: var(--mat-sys-error); }
  `,
})
export class AdvisingPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly dialog = inject(MatDialog);
  protected readonly i18n = inject(I18nService);
  protected readonly standingClass = standingClass;

  protected readonly busy = signal(false);
  protected readonly view = signal<'pending' | 'advisees'>('pending');
  protected readonly pending = signal<Enrollment[]>([]);
  protected readonly advisees = signal<Student[]>([]);

  /** Requests grouped by student, so an advisor sees a student's whole plan at once. */
  protected readonly byStudent = computed(() => {
    const groups = new Map<number, { studentId: number; studentName: string; studentNumber: string; student: Student | null; items: Enrollment[] }>();
    for (const e of this.pending()) {
      let group = groups.get(e.studentId);
      if (!group) {
        group = { studentId: e.studentId, studentName: e.studentName, studentNumber: e.studentNumber,
                  student: this.advisees().find((s) => s.id === e.studentId) ?? null, items: [] };
        groups.set(e.studentId, group);
      }
      group.items.push(e);
    }
    return [...groups.values()].sort((a, b) => a.studentName.localeCompare(b.studentName));
  });

  constructor() {
    runRequest(this.busy, this.notify, this.api.pendingApprovals(), (list) => this.pending.set(list));
    this.api.advisees(inject(AuthService).instructorId()).subscribe({
      next: (list) => this.advisees.set([...list].sort((a, b) => a.fullName.localeCompare(b.fullName))),
      error: (e: unknown) => this.notify.error(e),
    });
  }

  protected approve(e: Enrollment): void {
    this.decide(e, true, null);
  }

  protected reject(e: Enrollment): void {
    commentDialog(this.dialog, {
      title: this.i18n.t('advising.rejectTitle', { code: e.courseCode, name: e.studentName }),
      label: this.i18n.t('advising.reason'),
      confirm: this.i18n.t('advising.reject'),
      minLength: 3,
    })
      .pipe(filter((c): c is string => !!c))
      .subscribe((comment) => this.decide(e, false, comment));
  }

  private decide(e: Enrollment, approve: boolean, comment: string | null): void {
    runRequest(this.busy, this.notify, this.api.decide(e.id, approve, comment), () => {
      this.pending.update((list) => list.filter((x) => x.id !== e.id));
      this.notify.success(this.i18n.t(approve ? 'advising.approved' : 'advising.rejected', { code: e.courseCode }));
    });
  }
}
