import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { Enrollment, Section, TimetableEntry } from '../../core/models';
import { SemesterService } from '../../core/semester.service';
import { StaffService } from '../../core/staff.service';
import { TranslatePipe } from '../../i18n/i18n.service';
import { isEditable } from '../../shared/labels';
import { shortTime, today } from '../../shared/time';
import { departmentSections } from '../approvals/department-sections';

/** Today's classes and what is waiting on the instructor: marks to enter, registrations to approve, sheets to review. */
@Component({
  selector: 'app-home-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'home.hello' | t: { name: name() } }}</h1>
    @if (loading()) { <mat-progress-bar mode="indeterminate" /> }

    <div class="todo">
      <a class="todo-item" routerLink="/sections">
        <mat-icon>edit_note</mat-icon>
        <strong>{{ marksToEnter() }}</strong>
        <span>{{ 'home.marksToEnter' | t }}</span>
      </a>
      <a class="todo-item" routerLink="/advising">
        <mat-icon>how_to_reg</mat-icon>
        <strong>{{ pending().length }}</strong>
        <span>{{ 'home.toApprove' | t }}</span>
      </a>
      @if (staff.isHead()) {
        <a class="todo-item" routerLink="/approvals">
          <mat-icon>fact_check</mat-icon>
          <strong>{{ toReview() }}</strong>
          <span>{{ 'home.toReview' | t }}</span>
        </a>
      }
    </div>

    <section class="card">
      <div class="card-head">
        <h2>{{ 'home.today' | t: { day: ('day.' + day | t) } }}</h2>
        <a mat-button routerLink="/timetable">{{ 'home.week' | t }}</a>
      </div>
      @for (entry of todaysClasses(); track $index) {
        <a class="class-row" [routerLink]="['/sections', entry.sectionId]">
          <div class="time ltr">{{ shortTime(entry.startTime) }}<span>{{ shortTime(entry.endTime) }}</span></div>
          <div class="what">
            <strong dir="auto"><span class="ltr">{{ entry.courseCode }}</span> · {{ entry.courseTitle }}</strong>
            <span>{{ 'meetingType.' + entry.type | t }} · {{ 'common.section' | t }} <span class="ltr">{{ entry.sectionCode }}</span> · {{ entry.roomName }}</span>
          </div>
          <mat-icon class="go">chevron_right</mat-icon>
        </a>
      } @empty {
        <p class="muted">{{ 'home.noClasses' | t }}</p>
      }
    </section>

    <section class="card">
      <div class="card-head">
        <h2>{{ 'nav.notifications' | t }}</h2>
        <a mat-button routerLink="/notifications">{{ 'common.seeAll' | t }}</a>
      </div>
      @for (n of staff.unread().slice(0, 3); track n.id) {
        <div class="notice"><strong>{{ n.title }}</strong><p>{{ n.body }}</p></div>
      } @empty {
        <p class="muted">{{ 'notifications.allRead' | t }}</p>
      }
    </section>
  `,
  styles: `
    .todo { display: grid; grid-template-columns: repeat(auto-fit, minmax(140px, 1fr)); gap: 8px; margin-bottom: 16px; }
    .todo-item { display: flex; flex-direction: column; gap: 4px; padding: 12px; border-radius: 16px; text-decoration: none;
                 background: var(--mat-sys-surface-container); color: var(--mat-sys-on-surface); }
    .todo-item mat-icon { color: var(--mat-sys-primary); }
    .todo-item strong { font: var(--mat-sys-headline-small); }
    .todo-item span { font: var(--mat-sys-label-medium); color: var(--mat-sys-on-surface-variant); }
    .class-row { display: flex; align-items: center; gap: 16px; padding: 10px 0; border-top: 1px solid var(--mat-sys-outline-variant);
                 color: inherit; text-decoration: none; }
    .class-row:first-of-type { border-top: 0; }
    .time { display: flex; flex-direction: column; font: var(--mat-sys-title-small); min-width: 48px; }
    .time span { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .what { flex: 1; display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .what span { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .go { color: var(--mat-sys-on-surface-variant); }
    :host-context([dir='rtl']) .go { transform: scaleX(-1); }
    .notice { padding: 8px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .notice:first-of-type { border-top: 0; }
    .notice p { margin: 2px 0 0; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class HomePage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly semesters = inject(SemesterService);
  protected readonly staff = inject(StaffService);
  protected readonly shortTime = shortTime;
  protected readonly day = today();

  protected readonly loading = signal(true);
  private readonly timetable = signal<TimetableEntry[]>([]);
  private readonly sections = signal<Section[]>([]);
  private readonly departmentSheets = signal<Section[]>([]);
  protected readonly pending = signal<Enrollment[]>([]);

  protected readonly name = computed(() => this.staff.profile()?.fullName ?? this.auth.user()?.displayName ?? '');
  protected readonly todaysClasses = computed(() =>
    this.timetable().filter((e) => e.day === this.day).sort((a, b) => a.startTime.localeCompare(b.startTime)),
  );
  protected readonly marksToEnter = computed(() => this.sections().filter((s) => isEditable(s.gradeStatus)).length);
  protected readonly toReview = computed(() => this.departmentSheets().filter((s) => s.gradeStatus === 'Submitted').length);

  constructor() {
    const instructorId = this.auth.instructorId();
    this.api.pendingApprovals().subscribe({ next: (p) => this.pending.set(p), error: () => undefined });

    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      if (semesterId === null) return;
      this.loading.set(true);
      const sub = forkJoin({
        timetable: this.api.timetable(instructorId, semesterId).pipe(catchError(() => of([] as TimetableEntry[]))),
        sections: this.api.sections(semesterId, instructorId).pipe(catchError(() => of([] as Section[]))),
      }).subscribe(({ timetable, sections }) => {
        this.timetable.set(timetable);
        this.sections.set(sections);
        this.loading.set(false);
      });
      onCleanup(() => sub.unsubscribe());
    });

    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      const departments = this.staff.headOf();
      if (semesterId === null || departments.length === 0) return;
      const sub = departmentSections(this.api, departments, semesterId)
        .pipe(catchError(() => of([] as Section[])))
        .subscribe((s) => this.departmentSheets.set(s));
      onCleanup(() => sub.unsubscribe());
    });
  }
}
