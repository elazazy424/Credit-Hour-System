import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { catchError, filter, forkJoin, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { AvailableSection, CourseInfo, Enrollment, RegistrationSummary, WaitlistEntry } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { saveBlob } from '../../shared/download';
import { enrollmentClass } from '../../shared/labels';
import { matches, runRequest } from '../../shared/run';
import { meetingSummary } from '../../shared/time';

const ACTIVE: Enrollment['status'][] = ['Registered', 'PendingApproval'];

@Component({
  selector: 'app-registration-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatButtonToggleModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule, TranslatePipe],
  template: `
    <div class="page-header">
      <h1 class="page-title">{{ 'nav.registration' | t }}</h1>
      <span class="spacer"></span>
      <button mat-stroked-button (click)="certificate()" [disabled]="busy() || !hasRegistered()">
        <mat-icon>download</mat-icon>{{ 'registration.certificate' | t }}
      </button>
    </div>

    @if (loading() || busy()) { <mat-progress-bar mode="indeterminate" /> }

    @if (summary(); as s) {
      <section class="card">
        <div class="card-head">
          <h2>{{ s.semesterName }}</h2>
          <span class="chip" [class.good]="s.registrationOpen">{{ (s.registrationOpen ? 'registration.open' : 'registration.closed') | t }}</span>
        </div>
        <p>{{ 'registration.hours' | t: { registered: s.registeredHours, maximum: s.maximumHours } }}</p>
        <mat-progress-bar mode="determinate" [value]="(s.registeredHours / (s.maximumHours || 1)) * 100" />
        @if (s.minimumHours > 0) {
          <p class="muted">{{ 'registration.minimum' | t: { minimum: s.minimumHours } }}</p>
        }
        @if (s.notRegisteredWarning) {
          <div class="alert bad"><mat-icon>report</mat-icon><div>{{ 'registration.notRegisteredWarning' | t }}</div></div>
        } @else if (s.belowMinimum && s.registeredHours > 0) {
          <div class="alert warn"><mat-icon>trending_down</mat-icon><div>{{ 'registration.belowMinimum' | t: { minimum: s.minimumHours } }}</div></div>
        }
        @if (semesters.selected(); as sem) {
          <p class="muted">{{ 'registration.deadlines' | t: { addDrop: i18n.date(sem.addDropDeadline), withdraw: i18n.date(sem.withdrawDeadline) } }}</p>
        }
        @for (hold of s.activeHolds; track $index) {
          <div class="alert bad"><mat-icon>block</mat-icon><div>{{ hold }}</div></div>
        }
      </section>

      <h2 class="section-title">{{ 'registration.myCourses' | t }}</h2>
      @for (e of current(); track e.id) {
        <div class="card row-card">
          <div class="grow">
            <strong dir="auto"><span class="ltr">{{ e.courseCode }}</span> · {{ e.courseTitle }}</strong>
            <span class="muted">{{ 'common.section' | t }} <span class="ltr">{{ e.sectionCode }}</span> · {{ 'common.hoursCount' | t: { count: e.creditHours } }}
              @if (e.isRetake) { · {{ 'registration.retake' | t }} }</span>
            @if (e.advisorComment) { <span class="muted">{{ 'registration.advisorSaid' | t }}: {{ e.advisorComment }}</span> }
          </div>
          <span [class]="enrollmentClass(e.status)">{{ 'enrollmentStatus.' + e.status | t }}</span>
          @if (canDrop(e)) {
            <button mat-button class="danger-text" (click)="drop(e)" [disabled]="busy()">{{ 'registration.drop' | t }}</button>
          }
        </div>
      } @empty {
        <p class="muted">{{ 'registration.noCourses' | t }}</p>
      }

      @if (waiting().length) {
        <h2 class="section-title">{{ 'registration.waitlist' | t }}</h2>
        @for (w of waiting(); track w.id) {
          <div class="card row-card">
            <div class="grow">
              <strong class="ltr">{{ w.courseCode }} / {{ w.sectionCode }}</strong>
              <span class="muted">{{ 'registration.position' | t: { position: w.position } }} · {{ i18n.date(w.joinedAt) }}</span>
            </div>
            <button mat-button (click)="leave(w)" [disabled]="busy()">{{ 'registration.leaveWaitlist' | t }}</button>
          </div>
        }
      }

      <div class="page-header available-head">
        <h2 class="section-title">{{ 'registration.available' | t }}</h2>
        <span class="spacer"></span>
        <mat-button-toggle-group [value]="show()" (change)="show.set($event.value)" hideSingleSelectionIndicator>
          <mat-button-toggle value="open">{{ 'registration.canEnroll' | t }}</mat-button-toggle>
          <mat-button-toggle value="all">{{ 'common.all' | t }}</mat-button-toggle>
        </mat-button-toggle-group>
      </div>
      <mat-form-field class="search">
        <mat-icon matPrefix>search</mat-icon>
        <mat-label>{{ 'registration.search' | t }}</mat-label>
        <input matInput [value]="search()" (input)="search.set($any($event.target).value)" />
      </mat-form-field>

      @for (a of visible(); track a.section.id) {
        <div class="card section-card">
          <div class="card-head">
            <strong dir="auto"><span class="ltr">{{ a.section.courseCode }}</span> · {{ a.section.courseTitle }}</strong>
            <span class="chip">{{ 'common.hoursCount' | t: { count: a.section.creditHours } }}</span>
          </div>
          <span class="muted">{{ 'common.section' | t }} <span class="ltr">{{ a.section.code }}</span> ·
            {{ 'registration.seats' | t: { taken: a.section.enrolledCount, capacity: a.section.capacity } }}
            @if (a.section.waitlistCount) { · {{ 'registration.waiting' | t: { count: a.section.waitlistCount } }} }</span>
          @for (line of meetings(a); track $index) { <span class="meeting">{{ line }}</span> }
          <button mat-button class="details-toggle" (click)="toggleDetails(a.section.courseId)"
                  [attr.aria-expanded]="openDetails() === a.section.courseId">
            <mat-icon>{{ openDetails() === a.section.courseId ? 'expand_less' : 'expand_more' }}</mat-icon>
            {{ 'registration.details' | t }}
          </button>
          @if (openDetails() === a.section.courseId) {
            @if (details()[a.section.courseId]; as c) {
              <div class="details">
                @if (c.lectureHours || c.exerciseHours || c.practicalHours) {
                  <span class="muted">{{ 'registration.weekly' | t: { lecture: c.lectureHours, exercise: c.exerciseHours, lab: c.practicalHours } }}</span>
                }
                <p dir="auto">{{ c.description || ('registration.noDescription' | t) }}</p>
              </div>
            } @else {
              <mat-progress-bar mode="indeterminate" />
            }
          }

          @if (!a.canEnroll && a.reasons.length) {
            <ul class="reasons">@for (r of a.reasons; track $index) { <li>{{ r }}</li> }</ul>
          }
          @if (enrolledIn(a)) {
            <span class="chip good">{{ 'registration.alreadyIn' | t }}</span>
          } @else {
            <div class="card-actions">
              @if (a.canEnroll) {
                <button mat-flat-button (click)="enroll(a, false)" [disabled]="busy()">{{ 'registration.enroll' | t }}</button>
              } @else if (needsRetake(a)) {
                <button mat-stroked-button (click)="enroll(a, true)" [disabled]="busy()">{{ 'registration.enrollRetake' | t }}</button>
              }
              @if (isFull(a) && !onWaitlist(a)) {
                <button mat-stroked-button (click)="join(a)" [disabled]="busy()">{{ 'registration.joinWaitlist' | t }}</button>
              }
            </div>
          }
        </div>
      } @empty {
        @if (!loading()) { <p class="muted">{{ 'registration.noneAvailable' | t }}</p> }
      }
    }
  `,
  styles: `
    .row-card { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .grow { flex: 1; min-width: 200px; display: flex; flex-direction: column; gap: 2px; }
    .section-card { display: flex; flex-direction: column; gap: 4px; }
    .meeting { font: var(--mat-sys-body-small); }
    .details-toggle { align-self: flex-start; margin-inline-start: -12px; }
    .details { display: flex; flex-direction: column; gap: 4px; }
    .details p { margin: 0; font: var(--mat-sys-body-small); white-space: pre-line; }
    .reasons { margin: 4px 0; padding-inline-start: 20px; color: var(--mat-sys-error); font: var(--mat-sys-body-small); }
    .available-head { margin: 24px 0 0; }
    .available-head .section-title { margin: 0; }
    .search { width: 100%; max-width: 420px; margin: 8px 0; }
    .danger-text { --mat-button-text-label-text-color: var(--mat-sys-error); }
  `,
})
export class RegistrationPage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly notify = inject(NotifyService);
  private readonly dialog = inject(MatDialog);
  protected readonly semesters = inject(SemesterService);
  protected readonly i18n = inject(I18nService);
  protected readonly enrollmentClass = enrollmentClass;
  private readonly studentId = this.auth.studentId();

  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly summary = signal<RegistrationSummary | null>(null);
  protected readonly available = signal<AvailableSection[]>([]);
  private readonly waitlist = signal<WaitlistEntry[]>([]);
  protected readonly search = signal('');
  /** The course whose details are shown, and the details loaded so far (by course id). */
  protected readonly openDetails = signal<number | null>(null);
  protected readonly details = signal<Record<number, CourseInfo>>({});
  protected readonly show = signal<'open' | 'all'>('open');
  private readonly reload = signal(0);

  /** Dropped courses leave no trace on the transcript, so they are not listed; rejected ones show the advisor's comment. */
  protected readonly current = computed(() => (this.summary()?.enrollments ?? []).filter((e) => e.status !== 'Dropped'));
  protected readonly hasRegistered = computed(() => (this.summary()?.enrollments ?? []).some((e) => e.status === 'Registered'));
  protected readonly waiting = computed(() => {
    const sectionIds = new Set(this.available().map((a) => a.section.id));
    return this.waitlist().filter((w) => w.status === 'Waiting' && sectionIds.has(w.sectionId));
  });
  protected readonly visible = computed(() =>
    this.available()
      .filter((a) => this.show() === 'all' || a.canEnroll || this.isFull(a) || this.needsRetake(a))
      .filter((a) => matches(this.search(), a.section.courseCode, a.section.courseTitle))
      .sort((a, b) => a.section.courseCode.localeCompare(b.section.courseCode) || a.section.code.localeCompare(b.section.code)),
  );

  constructor() {
    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      this.reload();
      if (semesterId === null) return;
      this.loading.set(true);
      const sub = forkJoin({
        summary: this.api.registration(this.studentId, semesterId),
        available: this.api.availableSections(this.studentId, semesterId).pipe(catchError(() => of([] as AvailableSection[]))),
        waitlist: this.api.waitlist(this.studentId).pipe(catchError(() => of([] as WaitlistEntry[]))),
      }).subscribe({
        next: ({ summary, available, waitlist }) => {
          this.summary.set(summary);
          this.available.set(available);
          this.waitlist.set(waitlist);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.notify.error(e);
        },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }

  protected meetings(a: AvailableSection): string[] {
    return meetingSummary(a.section.meetings, this.i18n);
  }

  protected isFull(a: AvailableSection): boolean {
    return a.section.enrolledCount >= a.section.capacity;
  }

  /** The API refuses a passed course unless it is marked as a retake, and says so in its reasons. */
  protected needsRetake(a: AvailableSection): boolean {
    return !a.canEnroll && a.reasons.some((r) => r.includes('IsRetake'));
  }

  protected enrolledIn(a: AvailableSection): boolean {
    return (this.summary()?.enrollments ?? []).some((e) => e.sectionId === a.section.id && ACTIVE.includes(e.status));
  }

  protected onWaitlist(a: AvailableSection): boolean {
    return this.waitlist().some((w) => w.sectionId === a.section.id && w.status === 'Waiting');
  }

  protected canDrop(e: Enrollment): boolean {
    return ACTIVE.includes(e.status);
  }

  protected enroll(a: AvailableSection, isRetake: boolean): void {
    runRequest(this.busy, this.notify, this.api.enroll(this.studentId, a.section.id, isRetake), (outcome) => {
      this.notify.success(outcome.message || this.i18n.t('registration.enrolled', { code: a.section.courseCode }));
      this.refresh();
    });
  }

  protected drop(e: Enrollment): void {
    confirmAction(this.dialog, {
      title: this.i18n.t('registration.dropTitle', { code: e.courseCode }),
      message: this.i18n.t('registration.dropMessage'),
      confirm: this.i18n.t('registration.drop'),
      danger: true,
    })
      .pipe(filter(Boolean))
      .subscribe(() =>
        runRequest(this.busy, this.notify, this.api.drop(this.studentId, e.id), () => {
          this.notify.success(this.i18n.t('registration.dropped', { code: e.courseCode }));
          this.refresh();
        }),
      );
  }

  protected join(a: AvailableSection): void {
    runRequest(this.busy, this.notify, this.api.joinWaitlist(this.studentId, a.section.id), (entry) => {
      this.notify.success(this.i18n.t('registration.joined', { position: entry.position }));
      this.refresh();
    });
  }

  protected leave(w: WaitlistEntry): void {
    runRequest(this.busy, this.notify, this.api.leaveWaitlist(this.studentId, w.id), () => {
      this.notify.success(this.i18n.t('registration.left'));
      this.refresh();
    });
  }

  protected certificate(): void {
    const semesterId = this.semesters.selectedId();
    if (semesterId === null) return;
    runRequest(this.busy, this.notify, this.api.enrollmentCertificate(this.studentId, semesterId), (blob) =>
      saveBlob(blob, `enrollment-certificate-${semesterId}.pdf`),
    );
  }

  private refresh(): void {
    this.reload.update((n) => n + 1);
  }

  protected toggleDetails(courseId: number): void {
    if (this.openDetails() === courseId) {
      this.openDetails.set(null);
      return;
    }
    this.openDetails.set(courseId);
    if (this.details()[courseId]) return;
    this.api.course(courseId).subscribe({
      next: (c) => this.details.update((all) => ({ ...all, [courseId]: c })),
      error: (e: unknown) => {
        this.openDetails.set(null);
        this.notify.error(e);
      },
    });
  }
}
