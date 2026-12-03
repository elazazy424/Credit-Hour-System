import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { ApiService } from '../../core/api.service';
import { AttendanceEntry } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { runRequest } from '../../shared/run';

const MIN_WEEKS = 15;
const MAX_WEEKS = 30;

/** Takes attendance one week at a time: tick who was absent, then save. Teaching assistants can do this too. */
@Component({
  selector: 'app-attendance-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatCheckboxModule, MatIconModule, MatProgressBarModule, MatSelectModule, TranslatePipe],
  template: `
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }
    <section class="card">
      <div class="card-head">
        <mat-select class="week" [value]="week()" (valueChange)="selectWeek($event)" [aria-label]="'attendance.week' | t">
          @for (w of weeks(); track w) {
            <mat-option [value]="w">{{ 'attendance.weekN' | t: { week: w } }}</mat-option>
          }
        </mat-select>
        <span class="muted">{{ 'attendance.absentCount' | t: { count: absent().size, total: entries().length } }}</span>
      </div>
      <p class="muted hint">{{ 'attendance.hint' | t }}</p>

      @for (e of entries(); track e.enrollmentId) {
        <div class="student" [class.absent]="absent().has(e.enrollmentId)">
          <mat-checkbox [checked]="absent().has(e.enrollmentId)" (change)="toggle(e.enrollmentId)">{{ e.studentName }}</mat-checkbox>
          <span class="spacer"></span>
          <span class="muted ltr">{{ i18n.number(e.absencePercent, 0) }}%</span>
          @if (e.examBarred) { <span class="chip bad">{{ 'attendance.barred' | t }}</span> }
        </div>
      } @empty {
        @if (!busy()) { <p class="muted">{{ 'section.noStudents' | t }}</p> }
      }

      @if (entries().length) {
        <div class="card-actions">
          <button mat-flat-button (click)="save()" [disabled]="busy() || !dirty()">{{ 'attendance.save' | t: { week: week() } }}</button>
        </div>
      }
    </section>
  `,
  styles: `
    .week { width: 160px; font: var(--mat-sys-title-small); }
    .hint { font: var(--mat-sys-body-small); margin: 4px 0 8px; }
    .student { display: flex; align-items: center; gap: 8px; padding: 2px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .student.absent { background: var(--mat-sys-error-container); border-radius: 8px; }
    .spacer { flex: 1; }
  `,
})
export class AttendancePanel {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly semesters = inject(SemesterService);
  protected readonly i18n = inject(I18nService);

  readonly sectionId = input.required<number>();
  readonly semesterId = input.required<number>();

  protected readonly busy = signal(false);
  protected readonly entries = signal<AttendanceEntry[]>([]);
  protected readonly week = signal(1);
  /** Enrollments ticked absent for the chosen week. */
  protected readonly absent = signal(new Set<number>());
  protected readonly dirty = signal(false);

  protected readonly weeks = computed(() => {
    const recorded = Math.max(0, ...this.entries().flatMap((e) => e.absentWeeks));
    const count = Math.min(MAX_WEEKS, Math.max(MIN_WEEKS, recorded, this.semesterWeeks()));
    return Array.from({ length: count }, (_, i) => i + 1);
  });

  private readonly semester = computed(() => this.semesters.semesters().find((s) => s.id === this.semesterId()) ?? null);
  private readonly semesterWeeks = computed(() => {
    const s = this.semester();
    return s ? Math.ceil((Date.parse(s.endDate) - Date.parse(s.startDate)) / (7 * 86_400_000)) : 0;
  });

  constructor() {
    effect(() => {
      const id = this.sectionId();
      runRequest(this.busy, this.notify, this.api.attendance(id), (list) => {
        this.entries.set([...list].sort((a, b) => a.studentName.localeCompare(b.studentName)));
        this.selectWeek(this.currentWeek());
      });
    });
  }

  /** The teaching week today falls in, so the page opens on it. */
  private currentWeek(): number {
    const s = this.semester();
    if (!s) return 1;
    const week = Math.floor((Date.now() - Date.parse(s.startDate)) / (7 * 86_400_000)) + 1;
    return Math.min(Math.max(week, 1), this.weeks().length);
  }

  protected selectWeek(week: number): void {
    this.week.set(week);
    this.absent.set(new Set(this.entries().filter((e) => e.absentWeeks.includes(week)).map((e) => e.enrollmentId)));
    this.dirty.set(false);
  }

  protected toggle(enrollmentId: number): void {
    const next = new Set(this.absent());
    if (next.has(enrollmentId)) next.delete(enrollmentId);
    else next.add(enrollmentId);
    this.absent.set(next);
    this.dirty.set(true);
  }

  protected save(): void {
    const week = this.week();
    runRequest(this.busy, this.notify, this.api.saveAttendance(this.sectionId(), week, [...this.absent()]), (list) => {
      this.entries.set([...list].sort((a, b) => a.studentName.localeCompare(b.studentName)));
      this.selectWeek(week);
      this.notify.success(this.i18n.t('attendance.saved', { week }));
    });
  }
}
