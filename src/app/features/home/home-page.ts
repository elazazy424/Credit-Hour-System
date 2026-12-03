import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { Hold, RegistrationSummary, TimetableEntry } from '../../core/models';
import { SemesterService } from '../../core/semester.service';
import { StudentService } from '../../core/student.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { shortTime, today } from '../../shared/time';
import { standingClass } from '../../shared/labels';

/** Today's classes and what needs the student's attention: holds, registration, unread notices. */
@Component({
  selector: 'app-home-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'home.hello' | t: { name: firstName() } }}</h1>

    @if (student.details(); as d) {
      <div class="stats">
        <div class="stat"><span>{{ 'common.gpa' | t }}</span><strong class="ltr">{{ i18n.number(d.summary.cumulativeGpa) }}</strong></div>
        <div class="stat"><span>{{ 'common.earnedHours' | t }}</span><strong>{{ d.summary.earnedCreditHours }}</strong></div>
        <div class="stat"><span>{{ 'common.standing' | t }}</span>
          <strong><span class="chip" [class]="standingClass(d.summary.standing)">{{ 'standing.' + d.summary.standing | t }}</span></strong>
        </div>
      </div>
    }

    @if (loading()) { <mat-progress-bar mode="indeterminate" /> }

    @for (hold of holds(); track hold.id) {
      <div class="alert bad">
        <mat-icon>block</mat-icon>
        <div>
          <strong>{{ 'holdType.' + hold.type | t }} {{ 'home.hold' | t }}</strong>
          <p>{{ hold.reason }}</p>
          @if (hold.blocksRegistration) { <p class="muted">{{ 'home.holdBlocks' | t }}</p> }
        </div>
      </div>
    }

    @if (registration(); as r) {
      <section class="card">
        <div class="card-head">
          <h2>{{ 'nav.registration' | t }}</h2>
          <span class="chip" [class.good]="r.registrationOpen">{{ (r.registrationOpen ? 'registration.open' : 'registration.closed') | t }}</span>
        </div>
        <p>{{ 'registration.hours' | t: { registered: r.registeredHours, maximum: r.maximumHours } }}</p>
        <mat-progress-bar mode="determinate" [value]="(r.registeredHours / (r.maximumHours || 1)) * 100" />
        @if (pending() > 0) {
          <p class="muted">{{ 'home.pending' | t: { count: pending() } }}</p>
        }
        <div class="card-actions">
          <a mat-button routerLink="/registration">{{ (r.registrationOpen ? 'home.register' : 'home.viewCourses') | t }}</a>
        </div>
      </section>
    }

    <section class="card">
      <div class="card-head">
        <h2>{{ 'home.today' | t: { day: ('day.' + day | t) } }}</h2>
        <a mat-button routerLink="/timetable">{{ 'home.week' | t }}</a>
      </div>
      @for (entry of todaysClasses(); track $index) {
        <div class="class-row">
          <div class="time ltr">{{ shortTime(entry.startTime) }}<span>{{ shortTime(entry.endTime) }}</span></div>
          <div class="what">
            <strong dir="auto"><span class="ltr">{{ entry.courseCode }}</span> · {{ entry.courseTitle }}</strong>
            <span>{{ 'meetingType.' + entry.type | t }} · {{ entry.roomName }} · {{ entry.instructorName }}</span>
          </div>
        </div>
      } @empty {
        <p class="muted">{{ 'home.noClasses' | t }}</p>
      }
    </section>

    <section class="card">
      <div class="card-head">
        <h2>{{ 'nav.notifications' | t }}</h2>
        <a mat-button routerLink="/notifications">{{ 'common.seeAll' | t }}</a>
      </div>
      @for (n of student.unread().slice(0, 3); track n.id) {
        <div class="notice"><strong>{{ n.title }}</strong><p>{{ n.body }}</p></div>
      } @empty {
        <p class="muted">{{ 'notifications.allRead' | t }}</p>
      }
    </section>
  `,
  styles: `
    .class-row { display: flex; gap: 16px; padding: 10px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .class-row:first-of-type { border-top: 0; }
    .time { display: flex; flex-direction: column; font: var(--mat-sys-title-small); min-width: 48px; }
    .time span { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .what { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .what span { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .notice { padding: 8px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .notice:first-of-type { border-top: 0; }
    .notice p { margin: 2px 0 0; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class HomePage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly semesters = inject(SemesterService);
  protected readonly student = inject(StudentService);
  protected readonly i18n = inject(I18nService);
  protected readonly shortTime = shortTime;
  protected readonly standingClass = standingClass;
  protected readonly day = today();

  protected readonly loading = signal(true);
  protected readonly holds = signal<Hold[]>([]);
  protected readonly registration = signal<RegistrationSummary | null>(null);
  private readonly timetable = signal<TimetableEntry[]>([]);

  protected readonly firstName = computed(() => {
    const name = this.student.details()?.summary.fullName ?? this.auth.user()?.displayName ?? '';
    return name.split(' ')[0];
  });
  protected readonly todaysClasses = computed(() =>
    this.timetable().filter((e) => e.day === this.day).sort((a, b) => a.startTime.localeCompare(b.startTime)),
  );
  protected readonly pending = computed(() => this.registration()?.enrollments.filter((e) => e.status === 'PendingApproval').length ?? 0);

  constructor() {
    const studentId = this.auth.studentId();
    this.api.holds(studentId).subscribe({ next: (h) => this.holds.set(h), error: () => undefined });

    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      if (semesterId === null) return;
      this.loading.set(true);
      const sub = forkJoin({
        registration: this.api.registration(studentId, semesterId).pipe(catchError(() => of(null))),
        timetable: this.api.timetable(studentId, semesterId).pipe(catchError(() => of([] as TimetableEntry[]))),
      }).subscribe(({ registration, timetable }) => {
        this.registration.set(registration);
        this.timetable.set(timetable);
        this.loading.set(false);
      });
      onCleanup(() => sub.unsubscribe());
    });
  }
}
