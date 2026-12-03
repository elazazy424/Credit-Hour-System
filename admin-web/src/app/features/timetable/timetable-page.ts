import { ChangeDetectionStrategy, Component, OnInit, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { DayOfWeek, Instructor, Meeting, Room, Section, WEEK_DAYS } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { minutes, shortTime } from '../../shared/time';

type View = 'all' | 'room' | 'instructor';

interface Block {
  meeting: Meeting;
  section: Section;
  top: number;
  height: number;
  lane: number;
  lanes: number;
  clash: boolean;
}

const HOUR_HEIGHT = 56;
const DEFAULT_START = 8 * 60;
const DEFAULT_END = 18 * 60;

@Component({
  selector: 'app-timetable-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonToggleModule, MatFormFieldModule, MatIconModule, MatProgressBarModule, MatSelectModule, MatTooltipModule, RouterLink, TranslatePipe],
  templateUrl: './timetable-page.html',
  styleUrl: './timetable-page.scss',
})
export class TimetablePage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  protected readonly i18n = inject(I18nService);
  protected readonly semesters = inject(SemesterService);

  /** ?room=3 or ?instructor=5 opens that room's or instructor's week. */
  readonly room = input<string>();
  readonly instructor = input<string>();

  protected readonly view = signal<View>('all');
  protected readonly roomId = signal<number | null>(null);
  protected readonly instructorId = signal<number | null>(null);
  protected readonly sections = signal<Section[]>([]);
  protected readonly rooms = signal<Room[]>([]);
  protected readonly instructors = signal<Instructor[]>([]);
  protected readonly loading = signal(false);
  protected readonly failed = signal(false);

  /** Meetings shown with the current view and selection. */
  private readonly shown = computed(() => {
    const view = this.view();
    const pairs = this.sections().flatMap((section) => section.meetings.map((meeting) => ({ meeting, section })));
    if (view === 'room') return pairs.filter((p) => p.meeting.roomId === this.roomId());
    if (view === 'instructor') return pairs.filter((p) => p.meeting.instructorId === this.instructorId());
    return pairs;
  });

  /** First and last hour on the grid: 08:00–18:00, stretched to fit the meetings. */
  protected readonly range = computed(() => {
    let start = DEFAULT_START;
    let end = DEFAULT_END;
    for (const { meeting } of this.shown()) {
      start = Math.min(start, Math.floor(minutes(meeting.startTime) / 60) * 60);
      end = Math.max(end, Math.ceil(minutes(meeting.endTime) / 60) * 60);
    }
    return { start, end };
  });
  protected readonly hours = computed(() => {
    const { start, end } = this.range();
    return Array.from({ length: (end - start) / 60 }, (_, i) => `${String(start / 60 + i).padStart(2, '0')}:00`);
  });
  protected readonly gridHeight = computed(() => ((this.range().end - this.range().start) / 60) * HOUR_HEIGHT);

  /** Friday only appears when something is scheduled on it. */
  protected readonly days = computed<DayOfWeek[]>(() =>
    WEEK_DAYS.filter((d) => d !== 'Friday' || this.shown().some((p) => p.meeting.day === 'Friday')),
  );

  /** Blocks per day; overlapping meetings sit side by side (and are marked as clashes in room/instructor views). */
  protected readonly blocks = computed(() => {
    const { start } = this.range();
    const byDay = new Map<DayOfWeek, Block[]>();
    for (const day of this.days()) {
      const items = this.shown()
        .filter((p) => p.meeting.day === day)
        .sort((a, b) => minutes(a.meeting.startTime) - minutes(b.meeting.startTime));
      const laneEnds: number[] = [];
      const blocks: Block[] = items.map(({ meeting, section }) => {
        const from = minutes(meeting.startTime);
        const to = minutes(meeting.endTime);
        let lane = laneEnds.findIndex((end) => end <= from);
        if (lane === -1) lane = laneEnds.length;
        laneEnds[lane] = to;
        return { meeting, section, top: ((from - start) / 60) * HOUR_HEIGHT, height: ((to - from) / 60) * HOUR_HEIGHT, lane, lanes: 1, clash: false };
      });
      // Each block gets the lane count of the overlapping group it belongs to.
      for (const block of blocks) {
        const from = minutes(block.meeting.startTime);
        const to = minutes(block.meeting.endTime);
        const overlapping = blocks.filter((b) => minutes(b.meeting.startTime) < to && from < minutes(b.meeting.endTime));
        block.lanes = Math.max(...overlapping.map((b) => b.lane)) + 1;
        block.clash = this.view() !== 'all' && overlapping.length > 1;
      }
      byDay.set(day, blocks);
    }
    return byDay;
  });
  protected readonly meetingCount = computed(() => this.shown().length);
  protected readonly clashCount = computed(() => [...this.blocks().values()].flat().filter((b) => b.clash).length);
  protected readonly unscheduled = computed(() => this.sections().filter((s) => s.meetings.length === 0));

  protected readonly shortTime = shortTime;

  constructor() {
    effect(() => {
      const semesterId = this.semesters.selectedId();
      untracked(() => this.load(semesterId));
    });
    effect(() => {
      const room = Number(this.room());
      const instructor = Number(this.instructor());
      untracked(() => {
        if (room) this.show('room', room);
        else if (instructor) this.show('instructor', instructor);
      });
    });
  }

  ngOnInit(): void {
    this.api.rooms().subscribe({
      next: (r) => {
        this.rooms.set(r);
        if (this.roomId() === null) this.roomId.set(r[0]?.id ?? null);
      },
      error: () => undefined,
    });
    this.api.allInstructors().subscribe({
      next: (i) => {
        this.instructors.set(i);
        if (this.instructorId() === null) this.instructorId.set(i[0]?.id ?? null);
      },
      error: () => undefined,
    });
  }

  protected show(view: View, id?: number): void {
    this.view.set(view);
    if (view === 'room' && id) this.roomId.set(id);
    if (view === 'instructor' && id) this.instructorId.set(id);
  }

  protected tooltip(block: Block): string {
    const m = block.meeting;
    return `${block.section.courseCode}/${block.section.code} ${block.section.courseTitle}\n` +
      `${this.i18n.t('meetingType.' + m.type)} · ${shortTime(m.startTime)}–${shortTime(m.endTime)}\n${m.roomName} · ${m.instructorName}`;
  }

  private load(semesterId: number | null): void {
    this.sections.set([]);
    if (!semesterId) return;
    this.loading.set(true);
    this.failed.set(false);
    this.api.allSections(semesterId).subscribe({
      next: (s) => {
        this.sections.set(s);
        this.loading.set(false);
      },
      error: (e: unknown) => {
        this.loading.set(false);
        this.failed.set(true);
        this.notify.error(e);
      },
    });
  }
}
