import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Observable, filter, forkJoin, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import {
  Enrollment, MinimumLoadException, NonRegistrationWarning, PrerequisiteWaiver, Semester, Student, Suspension, TransferCredit,
} from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { runRequest } from '../../shared/run';
import { DecisionData, DecisionResult, askDecision } from './decision-dialog';

/** Most semesters a student's enrollment can be suspended for (bylaw art. 10). */
export const MAX_SUSPENSIONS = 4;

/** Regular (Fall or Spring) semesters: suspensions and the final chance never start in a summer. */
export function regularSemesters(semesters: Semester[]): Semester[] {
  return semesters.filter((s) => s.term !== 'Summer');
}

/** The semesters in which the student still has courses to withdraw from. */
export function semestersWithCourses(enrollments: Enrollment[], semesters: Semester[]): Semester[] {
  const ids = new Set(enrollments.filter((e) => e.status === 'Registered' || e.status === 'PendingApproval').map((e) => e.semesterId));
  return semesters.filter((s) => ids.has(s.id));
}

/**
 * Board decisions the registrar records for one student: late and semester withdrawals, accepted absence
 * excuses, prerequisite waivers, suspensions and the final chance. The API checks every rule again.
 */
@Component({
  selector: 'app-student-decisions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatIconModule, MatMenuModule, MatProgressBarModule, MatTooltipModule, TranslatePipe],
  template: `
    <section class="decisions">
      <h3>{{ 'decisions.title' | t }}</h3>
      <p class="hint">{{ 'decisions.help' | t }}</p>
      @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

      @if (student().standing === 'Dismissed') {
        <div class="callout">
          <span>{{ 'decisions.finalChanceHelp' | t }}</span>
          <button mat-flat-button (click)="finalChance()" [disabled]="busy()">{{ 'decisions.finalChance' | t }}</button>
        </div>
      }

      <div class="block-head">
        <h4>{{ 'decisions.courses' | t }}</h4>
        <button mat-stroked-button (click)="withdrawSemester()" [disabled]="busy() || !withdrawableSemesters().length">
          {{ 'decisions.semesterWithdrawal' | t }}
        </button>
      </div>
      @if (actionable().length) {
        @for (e of actionable(); track e.id) {
          <div class="item">
            <div>
              <strong><span class="ltr">{{ e.courseCode }}</span>@if (e.letterGrade) { · <span class="ltr">{{ e.letterGrade }}</span> }</strong>
              <span class="hint">{{ e.semesterName }} · {{ 'enrollmentStatus.' + e.status | t }}</span>
            </div>
            <button mat-icon-button [matMenuTriggerFor]="menu" [disabled]="busy()" [attr.aria-label]="'decisions.actionsFor' | t: { code: e.courseCode }">
              <mat-icon>more_vert</mat-icon>
            </button>
            <mat-menu #menu="matMenu">
              @if (e.status === 'Registered') {
                <button mat-menu-item (click)="lateWithdraw(e)"><mat-icon>logout</mat-icon>{{ 'decisions.lateWithdrawal' | t }}</button>
              }
              <button mat-menu-item (click)="excuseAbsence(e)"><mat-icon>event_available</mat-icon>{{ 'decisions.excuseAbsence' | t }}</button>
              @if (e.status === 'Registered') {
                <button mat-menu-item (click)="missedFinal(e)"><mat-icon>event_busy</mat-icon>{{ 'decisions.missedFinal' | t }}</button>
              }
              @if (e.letterGrade === 'I') {
                <button mat-menu-item (click)="makeupFinal(e)"><mat-icon>edit_note</mat-icon>{{ 'decisions.makeupFinal' | t }}</button>
              }
            </mat-menu>
          </div>
        }
      } @else {
        <p class="hint">{{ 'decisions.noCourses' | t }}</p>
      }

      <div class="block-head">
        <h4>{{ 'decisions.suspensions' | t }} <span class="hint ltr">({{ suspensions().length }} / {{ maxSuspensions }})</span></h4>
        <button mat-stroked-button (click)="suspend()" [disabled]="busy() || suspensions().length >= maxSuspensions">
          {{ 'decisions.suspend' | t }}
        </button>
      </div>
      @for (s of suspensions(); track s.id) {
        <div class="item">
          <div><strong>{{ s.semesterName }}</strong><span class="hint">{{ s.reason }}</span></div>
          <button mat-icon-button (click)="cancelSuspension(s)" [disabled]="busy()" [matTooltip]="'decisions.cancelSuspension' | t"
                  [attr.aria-label]="'decisions.cancelSuspension' | t"><mat-icon>close</mat-icon></button>
        </div>
      } @empty {
        <p class="hint">{{ 'decisions.noSuspensions' | t }}</p>
      }

      <div class="block-head">
        <h4>{{ 'decisions.waivers' | t }}</h4>
        <button mat-stroked-button (click)="grantWaiver()" [disabled]="busy()">{{ 'decisions.grantWaiver' | t }}</button>
      </div>
      @for (w of waivers(); track w.id) {
        <div class="item">
          <div>
            <strong>{{ 'decisions.waiverLine' | t: { course: w.courseCode, required: w.requiredCourseCode } }}</strong>
            <span class="hint">{{ w.reason }}</span>
          </div>
          <button mat-icon-button (click)="revokeWaiver(w)" [disabled]="busy()" [matTooltip]="'decisions.revokeWaiver' | t"
                  [attr.aria-label]="'decisions.revokeWaiver' | t"><mat-icon>close</mat-icon></button>
        </div>
      } @empty {
        <p class="hint">{{ 'decisions.noWaivers' | t }}</p>
      }

      <div class="block-head">
        <h4>{{ 'decisions.transfers' | t }}</h4>
        <button mat-stroked-button (click)="addTransfer()" [disabled]="busy()">{{ 'decisions.addTransfer' | t }}</button>
      </div>
      @for (t of transfers(); track t.id) {
        <div class="item">
          <div>
            <strong><span class="ltr">{{ t.courseCode }}</span> · <span class="ltr">{{ t.letter }}</span> ({{ t.mark }})</strong>
            <span class="hint">{{ 'decisions.transferLine' | t: { course: t.originalCourse, institution: t.institution } }}
              @if (t.fromSemesterSystem) { · {{ 'decisions.semesterSystem' | t }} }</span>
          </div>
          <button mat-icon-button (click)="removeTransfer(t)" [disabled]="busy()" [matTooltip]="'decisions.removeTransfer' | t"
                  [attr.aria-label]="'decisions.removeTransfer' | t"><mat-icon>close</mat-icon></button>
        </div>
      } @empty {
        <p class="hint">{{ 'decisions.noTransfers' | t }}</p>
      }

      <div class="block-head">
        <h4>{{ 'decisions.minimumLoad' | t }}</h4>
        <button mat-stroked-button (click)="grantMinimumLoad()" [disabled]="busy()">{{ 'decisions.grantMinimumLoad' | t }}</button>
      </div>
      @for (x of minimumLoad(); track x.id) {
        <div class="item">
          <div><strong>{{ x.semesterName }}</strong><span class="hint">{{ x.reason }}</span></div>
          <button mat-icon-button (click)="revokeMinimumLoad(x)" [disabled]="busy()" [matTooltip]="'decisions.revokeMinimumLoad' | t"
                  [attr.aria-label]="'decisions.revokeMinimumLoad' | t"><mat-icon>close</mat-icon></button>
        </div>
      } @empty {
        <p class="hint">{{ 'decisions.noMinimumLoad' | t }}</p>
      }

      <div class="block-head">
        <h4>{{ 'decisions.notRegistered' | t }}</h4>
      </div>
      @for (w of notRegistered(); track w.id) {
        <div class="item">
          <div><strong>{{ w.semesterName }}</strong><span class="hint">{{ 'decisions.notRegisteredLine' | t }}</span></div>
          <button mat-stroked-button (click)="excuseNotRegistered(w)" [disabled]="busy()">{{ 'decisions.acceptExcuse' | t }}</button>
        </div>
      } @empty {
        <p class="hint">{{ 'decisions.noNotRegistered' | t }}</p>
      }
    </section>
  `,
  styles: `
    /* clip: the icon buttons' touch targets reach past the edge and would add a sideways scrollbar. */
    .decisions { margin-top: 24px; padding-top: 8px; border-top: 1px solid var(--mat-sys-outline-variant); overflow-x: clip; }
    .callout button, .block-head button { flex: none; }
    h3 { margin: 8px 0 0; font: var(--mat-sys-title-medium); }
    h4 { margin: 0; font: var(--mat-sys-title-small); }
    .hint { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .block-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin: 16px 0 6px; }
    .item { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 4px 0;
            border-top: 1px solid var(--mat-sys-outline-variant); }
    .item > div { display: flex; flex-direction: column; min-width: 0; }
    .callout { display: flex; align-items: center; gap: 12px; margin: 12px 0; padding: 10px 12px; border-radius: 8px;
               background: var(--mat-sys-error-container); color: var(--mat-sys-on-error-container); font: var(--mat-sys-body-small); }
  `,
})
export class StudentDecisions {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);
  private readonly semesterService = inject(SemesterService);
  protected readonly maxSuspensions = MAX_SUSPENSIONS;

  readonly student = input.required<Student>();
  /** Emitted after a decision is recorded, so the page can refresh the student's GPA and standing. */
  readonly changed = output<void>();

  protected readonly busy = signal(false);
  protected readonly enrollments = signal<Enrollment[]>([]);
  protected readonly suspensions = signal<Suspension[]>([]);
  protected readonly waivers = signal<PrerequisiteWaiver[]>([]);
  protected readonly transfers = signal<TransferCredit[]>([]);
  protected readonly minimumLoad = signal<MinimumLoadException[]>([]);
  protected readonly notRegistered = signal<NonRegistrationWarning[]>([]);

  /** Courses a decision can still change: registered, or completed (an excuse can turn a barred F into I). */
  protected readonly actionable = computed(() =>
    this.enrollments()
      .filter((e) => e.status === 'Registered' || e.status === 'Completed')
      .sort((a, b) => b.semesterId - a.semesterId || a.courseCode.localeCompare(b.courseCode)),
  );
  protected readonly withdrawableSemesters = computed(() => semestersWithCourses(this.enrollments(), this.semesterService.semesters()));

  constructor() {
    effect(() => {
      const id = this.student().id;
      untracked(() => this.load(id));
    });
  }

  private load(studentId: number): void {
    runRequest(
      this.busy,
      this.notify,
      forkJoin({
        enrollments: this.api.studentEnrollments(studentId),
        suspensions: this.api.suspensions(studentId),
        waivers: this.api.waivers(studentId),
        transfers: this.api.transferCredits(studentId),
        minimumLoad: this.api.minimumLoadExceptions(studentId),
        notRegistered: this.api.nonRegistrationWarnings(studentId),
      }),
      ({ enrollments, suspensions, waivers, transfers, minimumLoad, notRegistered }) => {
        this.enrollments.set(enrollments);
        this.suspensions.set(suspensions);
        this.waivers.set(waivers);
        this.transfers.set(transfers);
        this.minimumLoad.set(minimumLoad);
        this.notRegistered.set(notRegistered);
      },
    );
  }

  /** Asks for the decision, sends it, then reloads and tells the page. */
  private record<T>(data: DecisionData, send: (d: DecisionResult) => Observable<T>, done: string): void {
    askDecision(this.dialog, data)
      .pipe(filter((d): d is DecisionResult => !!d))
      .subscribe((decision) =>
        runRequest(this.busy, this.notify, send(decision), () => {
          this.notify.success(done);
          this.load(this.student().id);
          this.changed.emit();
        }),
      );
  }

  protected lateWithdraw(e: Enrollment): void {
    this.record(
      {
        title: this.i18n.t('decisions.lateWithdrawalTitle', { code: e.courseCode }),
        message: this.i18n.t('decisions.lateWithdrawalMessage'),
        confirm: this.i18n.t('decisions.withdraw'),
        excuse: true,
        danger: true,
      },
      (d) => this.api.lateWithdrawal(e.id, { excuseAccepted: d.excuseAccepted, reason: d.reason }),
      this.i18n.t('decisions.withdrawn', { code: e.courseCode }),
    );
  }

  protected excuseAbsence(e: Enrollment): void {
    this.record(
      {
        title: this.i18n.t('decisions.excuseTitle', { code: e.courseCode }),
        message: this.i18n.t('decisions.excuseMessage'),
        confirm: this.i18n.t('decisions.accept'),
      },
      (d) => this.api.excuseAbsence(e.id, d.reason),
      this.i18n.t('decisions.excused', { code: e.courseCode }),
    );
  }

  protected withdrawSemester(): void {
    this.record(
      {
        title: this.i18n.t('decisions.semesterWithdrawalTitle', { name: this.student().fullName }),
        message: this.i18n.t('decisions.semesterWithdrawalMessage'),
        confirm: this.i18n.t('decisions.withdraw'),
        semesters: this.withdrawableSemesters(),
        excuse: true,
        danger: true,
      },
      (d) => this.api.semesterWithdrawal(this.student().id, { semesterId: d.semesterId!, excuseAccepted: d.excuseAccepted, reason: d.reason }),
      this.i18n.t('decisions.semesterWithdrawn'),
    );
  }

  protected suspend(): void {
    const taken = new Set(this.suspensions().map((s) => s.semesterId));
    this.record(
      {
        title: this.i18n.t('decisions.suspendTitle', { name: this.student().fullName }),
        message: this.i18n.t('decisions.suspendMessage', { used: this.suspensions().length, max: MAX_SUSPENSIONS }),
        confirm: this.i18n.t('decisions.suspend'),
        semesters: regularSemesters(this.semesterService.semesters()).filter((s) => !taken.has(s.id)),
      },
      (d) => this.api.suspend(this.student().id, { semesterId: d.semesterId!, reason: d.reason }),
      this.i18n.t('decisions.suspended'),
    );
  }

  protected cancelSuspension(s: Suspension): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('decisions.cancelSuspension'),
      message: this.i18n.t('decisions.cancelSuspensionMessage', { semester: s.semesterName }),
      confirm: this.i18n.t('decisions.cancelSuspension'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true))
      .subscribe(() =>
        runRequest(this.busy, this.notify, this.api.cancelSuspension(this.student().id, s.id), () => {
          this.notify.success(this.i18n.t('decisions.suspensionCancelled'));
          this.load(this.student().id);
          this.changed.emit();
        }),
      );
  }

  protected grantWaiver(): void {
    this.busy.set(true);
    this.api
      .allCourses()
      .pipe(
        switchMap((courses) => {
          this.busy.set(false);
          return askDecision(this.dialog, {
            title: this.i18n.t('decisions.grantWaiverTitle', { name: this.student().fullName }),
            message: this.i18n.t('decisions.grantWaiverMessage'),
            confirm: this.i18n.t('decisions.grantWaiver'),
            courses: [...courses].sort((a, b) => a.code.localeCompare(b.code)),
          });
        }),
        filter((d): d is DecisionResult => !!d),
      )
      .subscribe({
        next: (d) =>
          runRequest(
            this.busy,
            this.notify,
            this.api.grantWaiver(this.student().id, { courseId: d.courseId!, requiredCourseId: d.requiredCourseId!, reason: d.reason }),
            (w) => {
              this.notify.success(this.i18n.t('decisions.waiverGranted', { course: w.courseCode }));
              this.load(this.student().id);
              this.changed.emit();
            },
          ),
        error: (e: unknown) => {
          this.busy.set(false);
          this.notify.error(e);
        },
      });
  }

  protected revokeWaiver(w: PrerequisiteWaiver): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('decisions.revokeWaiver'),
      message: this.i18n.t('decisions.revokeWaiverMessage', { course: w.courseCode, required: w.requiredCourseCode }),
      confirm: this.i18n.t('decisions.revokeWaiver'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true))
      .subscribe(() =>
        runRequest(this.busy, this.notify, this.api.revokeWaiver(this.student().id, w.id), () => {
          this.notify.success(this.i18n.t('decisions.waiverRevoked'));
          this.load(this.student().id);
          this.changed.emit();
        }),
      );
  }

  /** Art. 17: I with 60% of the coursework marks (at most 2 a semester), otherwise W. */
  protected missedFinal(e: Enrollment): void {
    this.record(
      {
        title: this.i18n.t('decisions.missedFinalTitle', { code: e.courseCode }),
        message: this.i18n.t('decisions.missedFinalMessage'),
        confirm: this.i18n.t('decisions.accept'),
        missedFinal: true,
      },
      (d) => this.api.missedFinal(e.id, { examDate: d.examDate, excuseSubmittedOn: d.excuseSubmittedOn, reason: d.reason }),
      this.i18n.t('decisions.missedFinalRecorded', { code: e.courseCode }),
    );
  }

  protected makeupFinal(e: Enrollment): void {
    this.record(
      {
        title: this.i18n.t('decisions.makeupFinalTitle', { code: e.courseCode }),
        message: this.i18n.t('decisions.makeupFinalMessage'),
        confirm: this.i18n.t('common.save'),
        finalMark: true,
      },
      (d) => this.api.makeupFinal(e.id, { final: d.final!, reason: d.reason }),
      this.i18n.t('decisions.makeupRecorded', { code: e.courseCode }),
    );
  }

  /** Art. 3: a course passed elsewhere, after academic clearing (not after 75% of the hours). */
  protected addTransfer(): void {
    this.busy.set(true);
    this.api
      .allCourses()
      .pipe(
        switchMap((courses) => {
          this.busy.set(false);
          return askDecision(this.dialog, {
            title: this.i18n.t('decisions.addTransferTitle', { name: this.student().fullName }),
            message: this.i18n.t('decisions.addTransferMessage'),
            confirm: this.i18n.t('decisions.addTransfer'),
            transferCourses: [...courses].sort((a, b) => a.code.localeCompare(b.code)),
          });
        }),
        filter((d): d is DecisionResult => !!d),
      )
      .subscribe({
        next: (d) =>
          runRequest(
            this.busy,
            this.notify,
            this.api.addTransferCredit(this.student().id, {
              courseId: d.courseId!, institution: d.institution, originalCourse: d.originalCourse, mark: d.mark!, reason: d.reason,
              fromSemesterSystem: d.fromSemesterSystem,
            }),
            (t) => {
              this.notify.success(this.i18n.t('decisions.transferAdded', { course: t.courseCode }));
              this.load(this.student().id);
              this.changed.emit();
            },
          ),
        error: (e: unknown) => {
          this.busy.set(false);
          this.notify.error(e);
        },
      });
  }

  protected removeTransfer(t: TransferCredit): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('decisions.removeTransfer'),
      message: this.i18n.t('decisions.removeTransferMessage', { course: t.courseCode }),
      confirm: this.i18n.t('decisions.removeTransfer'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true))
      .subscribe(() => this.after(this.api.removeTransferCredit(this.student().id, t.id), 'decisions.transferRemoved'));
  }

  /** Art. 13: the board lets the student study fewer than 9 hours in a semester. */
  protected grantMinimumLoad(): void {
    const taken = new Set(this.minimumLoad().map((x) => x.semesterId));
    this.record(
      {
        title: this.i18n.t('decisions.grantMinimumLoadTitle', { name: this.student().fullName }),
        message: this.i18n.t('decisions.grantMinimumLoadMessage'),
        confirm: this.i18n.t('decisions.grantMinimumLoad'),
        semesters: regularSemesters(this.semesterService.semesters()).filter((s) => !taken.has(s.id)),
      },
      (d) => this.api.grantMinimumLoadException(this.student().id, { semesterId: d.semesterId!, reason: d.reason }),
      this.i18n.t('decisions.minimumLoadGranted'),
    );
  }

  protected revokeMinimumLoad(x: MinimumLoadException): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('decisions.revokeMinimumLoad'),
      message: this.i18n.t('decisions.revokeMinimumLoadMessage', { semester: x.semesterName }),
      confirm: this.i18n.t('decisions.revokeMinimumLoad'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true))
      .subscribe(() => this.after(this.api.revokeMinimumLoadException(this.student().id, x.id), 'decisions.minimumLoadRevoked'));
  }

  /** Art. 11: the board accepted the excuse for not registering; the warning goes. */
  protected excuseNotRegistered(w: NonRegistrationWarning): void {
    this.record(
      {
        title: this.i18n.t('decisions.notRegisteredTitle', { semester: w.semesterName }),
        message: this.i18n.t('decisions.notRegisteredMessage'),
        confirm: this.i18n.t('decisions.acceptExcuse'),
      },
      (d) => this.api.excuseNonRegistration(this.student().id, w.id, d.reason),
      this.i18n.t('decisions.notRegisteredExcused'),
    );
  }

  private after(request: Observable<unknown>, done: string): void {
    runRequest(this.busy, this.notify, request, () => {
      this.notify.success(this.i18n.t(done));
      this.load(this.student().id);
      this.changed.emit();
    });
  }

  protected finalChance(): void {
    this.record(
      {
        title: this.i18n.t('decisions.finalChanceTitle', { name: this.student().fullName }),
        message: this.i18n.t('decisions.finalChanceMessage'),
        confirm: this.i18n.t('decisions.finalChance'),
        semesters: regularSemesters(this.semesterService.semesters()),
      },
      (d) => this.api.finalChance(this.student().id, { semesterId: d.semesterId!, reason: d.reason }),
      this.i18n.t('decisions.finalChanceGranted'),
    );
  }
}
