import { ChangeDetectionStrategy, Component, OnInit, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import {
  Course, DayOfWeek, DeliveryMode, Enrollment, Instructor, MEETING_TYPES, MeetingType, Room, Section, SectionSettings, WEEK_DAYS,
} from '../../core/models';
import { askDecision } from '../students/decision-dialog';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { ListState } from '../../shared/list-state';
import { runRequest } from '../../shared/run';
import { meetingSummary, toApiTime } from '../../shared/time';

interface SectionFilter {
  semesterId: number | null;
  search: string;
  courseId: number | null;
  page: number;
  pageSize: number;
}

@Component({
  selector: 'app-sections-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule,
    MatProgressBarModule, MatSelectModule, MatSidenavModule, MatSlideToggleModule, MatTableModule, MatTooltipModule, TranslatePipe,
  ],
  templateUrl: './sections-page.html',
  styles: `
    .seats { display: flex; flex-direction: column; gap: 2px; min-width: 90px; }
    .bar { height: 4px; border-radius: 2px; background: var(--mat-sys-surface-container-highest); overflow: hidden; }
    .bar div { height: 100%; background: var(--mat-sys-primary); }
    .bar.full div { background: var(--mat-sys-error); }
    .hint.bad { color: var(--mat-sys-error); }
    .toggle { align-self: center; }
    .meetings { font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
  `,
})
export class SectionsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18nService);
  protected readonly semesters = inject(SemesterService);

  /** ?edit=12 opens that section (used by the dashboard). */
  readonly edit = input<string>();

  protected readonly types = MEETING_TYPES;
  protected readonly days = WEEK_DAYS;
  protected readonly columns = ['course', 'code', 'seats', 'meetings', 'grades'];
  protected readonly filter = signal<SectionFilter>({ semesterId: this.semesters.selectedId(), search: '', courseId: null, page: 1, pageSize: 20 });
  protected readonly list = new ListState(this.filter, (f) => this.api.sections(f));
  protected readonly courses = signal<Course[]>([]);
  protected readonly rooms = signal<Room[]>([]);
  protected readonly instructors = signal<Instructor[]>([]);

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Section | null>(null);
  protected readonly saving = signal(false);
  protected readonly roster = signal<Enrollment[] | null>(null);
  protected readonly activeCourses = computed(() => this.courses().filter((c) => c.isActive));

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    courseId: [null as number | null, Validators.required],
    code: ['', [Validators.required, Validators.maxLength(10)]],
    capacity: [40, [Validators.required, Validators.min(1), Validators.max(2000)]],
    // Bylaw arts. 7, 8 and 26.
    minimumEnrollment: [0, [Validators.min(0), Validators.max(2000)]],
    deliveryMode: ['FaceToFace' as DeliveryMode],
    faceToFacePercent: [null as number | null, [Validators.min(60), Validators.max(70)]],
    /** Local date and time, as a datetime-local input gives it. */
    finalExamAt: [''],
    finalExamOnline: [false],
  });
  protected readonly meetingForm = this.fb.group({
    type: ['Lecture' as MeetingType],
    day: ['Sunday' as DayOfWeek],
    startTime: ['09:00', Validators.required],
    endTime: ['10:30', Validators.required],
    roomId: [null as number | null, Validators.required],
    instructorId: [null as number | null, Validators.required],
  });
  /** Rooms big enough for the section. */
  protected readonly roomCandidates = signal<Room[]>([]);

  protected readonly meetingSummary = (s: Section) => meetingSummary(s.meetings, this.i18n);

  constructor() {
    // Follow the semester chosen in the top bar.
    effect(() => {
      const semesterId = this.semesters.selectedId();
      untracked(() => this.filter.update((f) => (f.semesterId === semesterId ? f : { ...f, semesterId, page: 1 })));
    });
    effect(() => {
      const id = Number(this.edit());
      if (id) untracked(() => this.api.section(id).subscribe({ next: (s) => this.open(s), error: (e: unknown) => this.notify.error(e) }));
    });
    this.meetingForm.controls.type.valueChanges.subscribe(() => this.updateRoomCandidates());
  }

  ngOnInit(): void {
    this.api.allCourses().subscribe({ next: (c) => this.courses.set(c), error: () => undefined });
    this.api.rooms().subscribe({ next: (r) => { this.rooms.set(r); this.updateRoomCandidates(); }, error: () => undefined });
    this.api.allInstructors().subscribe({ next: (i) => this.instructors.set(i), error: () => undefined });
  }

  protected setFilter(change: Partial<SectionFilter>): void {
    this.filter.update((f) => ({ ...f, page: 1, ...change }));
  }

  protected onPage(event: PageEvent): void {
    this.filter.update((f) => ({ ...f, page: event.pageIndex + 1, pageSize: event.pageSize }));
  }

  protected fill(s: Section): number {
    return s.capacity ? Math.min(100, Math.round((s.enrolledCount / s.capacity) * 100)) : 0;
  }

  protected open(section: Section | null): void {
    this.editing.set(section);
    this.form.reset({
      courseId: section?.courseId ?? null, code: section?.code ?? '', capacity: section?.capacity ?? 40,
      minimumEnrollment: section?.minimumEnrollment ?? 0, deliveryMode: section?.deliveryMode ?? 'FaceToFace',
      faceToFacePercent: section?.faceToFacePercent ?? null, finalExamAt: toLocalInput(section?.finalExamAt ?? null),
      finalExamOnline: section?.finalExamOnline ?? false,
    });
    if (section) this.form.controls.courseId.disable();
    else this.form.controls.courseId.enable();
    this.roster.set(null);
    if (section) this.loadRoster(section.id);
    this.updateRoomCandidates();
    this.panelOpen.set(true);
  }

  protected close(): void {
    this.panelOpen.set(false);
    this.editing.set(null);
    if (this.edit()) void this.router.navigate([], { queryParams: { edit: null }, queryParamsHandling: 'merge' });
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { courseId, code, capacity, minimumEnrollment, deliveryMode, faceToFacePercent, finalExamAt, finalExamOnline } = this.form.getRawValue();
    const hybrid = deliveryMode === 'Hybrid';
    if (hybrid && faceToFacePercent === null) {
      this.form.controls.faceToFacePercent.setErrors({ required: true });
      this.form.markAllAsTouched();
      return;
    }
    const settings: SectionSettings = {
      minimumEnrollment: minimumEnrollment ?? 0,
      deliveryMode,
      faceToFacePercent: hybrid ? faceToFacePercent : null,
      finalExamAt: finalExamAt ? new Date(finalExamAt).toISOString() : null,
      finalExamOnline,
    };
    const existing = this.editing();
    const semesterId = this.filter().semesterId;
    if (!existing && !semesterId) return;
    const request = existing
      ? this.api.updateSection(existing.id, { code: code.trim().toUpperCase(), capacity, ...settings })
      : this.api.createSection({ courseId: courseId!, semesterId: semesterId!, code: code.trim().toUpperCase(), capacity, ...settings });
    runRequest(this.saving, this.notify, request, (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.open(saved);
      this.list.reload();
    });
  }

  /** Bylaw art. 8: cancels a section too few students registered for; its students are dropped and notified. */
  protected cancelSection(): void {
    const section = this.editing();
    if (!section) return;
    askDecision(this.dialog, {
      title: this.i18n.t('sections.cancelTitle'),
      message: this.i18n.t('sections.cancelMessage', {
        section: `${section.courseCode}/${section.code}`, count: section.enrolledCount, minimum: section.minimumEnrollment,
      }),
      confirm: this.i18n.t('sections.cancelSection'),
      danger: true,
    })
      .pipe(filter((d) => !!d), switchMap((d) => this.api.cancelSection(section.id, d!.reason)))
      .subscribe({
        next: (saved) => {
          this.notify.success(this.i18n.t('sections.cancelled'));
          this.open(saved);
          this.list.reload();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }

  protected remove(): void {
    const section = this.editing();
    if (!section) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('sections.deleteTitle'),
      message: this.i18n.t('sections.deleteMessage', { section: `${section.courseCode}/${section.code}` }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteSection(section.id)))
      .subscribe({
        next: () => {
          this.notify.success(this.i18n.t('common.deleted'));
          this.close();
          this.list.reload();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }

  protected addMeeting(): void {
    const section = this.editing();
    if (!section || this.meetingForm.invalid) {
      this.meetingForm.markAllAsTouched();
      return;
    }
    const value = this.meetingForm.getRawValue();
    const request = {
      ...value,
      startTime: toApiTime(value.startTime),
      endTime: toApiTime(value.endTime),
      roomId: value.roomId!,
      instructorId: value.instructorId!,
    };
    runRequest(this.saving, this.notify, this.api.addMeeting(section.id, request), (meeting) => {
      this.editing.set({ ...section, meetings: [...section.meetings, meeting] });
      this.list.reload();
    });
  }

  protected removeMeeting(meetingId: number): void {
    const section = this.editing();
    if (!section) return;
    runRequest(this.saving, this.notify, this.api.removeMeeting(section.id, meetingId), () => {
      this.editing.set({ ...section, meetings: section.meetings.filter((m) => m.id !== meetingId) });
      this.list.reload();
    });
  }

  private updateRoomCandidates(): void {
    const type = this.meetingForm.controls.type.value;
    const capacity = this.editing()?.capacity ?? 0;
    // The API requires the room to fit the section; rooms of the meeting's type come first.
    this.roomCandidates.set(
      this.rooms()
        .filter((r) => r.capacity >= capacity)
        .sort((a, b) => Number(b.type === type) - Number(a.type === type) || a.name.localeCompare(b.name)),
    );
  }

  private loadRoster(sectionId: number): void {
    this.api.roster(sectionId).subscribe({ next: (r) => this.roster.set(r), error: () => this.roster.set([]) });
  }
}

/** ISO date-time → the value of a datetime-local input, in local time. */
function toLocalInput(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
