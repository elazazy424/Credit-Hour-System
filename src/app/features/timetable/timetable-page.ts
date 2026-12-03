import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { TimetableEntry, WEEK_DAYS } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { TranslatePipe } from '../../i18n/i18n.service';
import { shortTime, today } from '../../shared/time';

/** The week as an agenda: one block per teaching day, classes in time order. Reads well on a phone. */
@Component({
  selector: 'app-timetable-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'nav.timetable' | t }}</h1>
    @if (loading()) { <mat-progress-bar mode="indeterminate" /> }

    @for (day of days(); track day.day) {
      <section class="card" [class.today]="day.day === todayName">
        <div class="card-head">
          <h2>{{ 'day.' + day.day | t }}</h2>
          @if (day.day === todayName) { <span class="chip info">{{ 'timetable.today' | t }}</span> }
        </div>
        @for (e of day.entries; track $index) {
          <a class="entry" [routerLink]="['/sections', e.sectionId]">
            <div class="time ltr">{{ shortTime(e.startTime) }}–{{ shortTime(e.endTime) }}</div>
            <div class="what">
              <strong dir="auto"><span class="ltr">{{ e.courseCode }}</span> · {{ e.courseTitle }}</strong>
              <span>{{ 'meetingType.' + e.type | t }} · {{ 'common.section' | t }} <span class="ltr">{{ e.sectionCode }}</span></span>
              <span><mat-icon inline>place</mat-icon> {{ e.roomName }}</span>
            </div>
          </a>
        }
      </section>
    } @empty {
      @if (!loading()) { <p class="muted">{{ 'timetable.empty' | t }}</p> }
    }
  `,
  styles: `
    .card.today { border-color: var(--mat-sys-primary); }
    .entry { color: inherit; text-decoration: none; display: flex; gap: 16px; padding: 10px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .entry:first-of-type { border-top: 0; }
    .time { font: var(--mat-sys-title-small); min-width: 92px; }
    .what { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .what span { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
  `,
})
export class TimetablePage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly notify = inject(NotifyService);
  private readonly semesters = inject(SemesterService);
  protected readonly shortTime = shortTime;
  protected readonly todayName = today();

  protected readonly loading = signal(true);
  private readonly entries = signal<TimetableEntry[]>([]);
  protected readonly days = computed(() =>
    WEEK_DAYS.map((day) => ({
      day,
      entries: this.entries().filter((e) => e.day === day).sort((a, b) => a.startTime.localeCompare(b.startTime)),
    })).filter((d) => d.entries.length > 0),
  );

  constructor() {
    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      if (semesterId === null) return;
      this.loading.set(true);
      const sub = this.api.timetable(this.auth.instructorId(), semesterId).subscribe({
        next: (entries) => {
          this.entries.set(entries);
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
}
