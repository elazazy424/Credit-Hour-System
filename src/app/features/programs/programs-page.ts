import { ChangeDetectionStrategy, Component, OnInit, computed, effect, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTableModule } from '@angular/material/table';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Course, CourseCategory, Department, Program, ProgramRequest, RankingEntry, StudyPlanCourse } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { matches, runRequest } from '../../shared/run';

interface PlanLevel {
  level: number;
  courses: StudyPlanCourse[];
  hours: number;
}

@Component({
  selector: 'app-programs-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule,
    MatSelectModule, MatSidenavModule, MatTableModule, TranslatePipe,
  ],
  templateUrl: './programs-page.html',
  styles: `
    .level { font: var(--mat-sys-label-large); margin: 12px 0 4px; display: flex; justify-content: space-between; }
    .level span { color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-label-medium); }
    .rank-row { display: flex; align-items: center; gap: 8px; padding: 6px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .rank-row .rank { width: 24px; text-align: center; }
    .rank-row .name { flex: 1; min-width: 0; }
    .rank-row .muted { color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-label-small); }
    .rank-row .gpa { font-variant-numeric: tabular-nums; }
  `,
})
export class ProgramsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  protected readonly i18n = inject(I18nService);

  /** ?department=3 filters to one department (linked from the departments page). */
  readonly department = input<string>();

  protected readonly levels = [1, 2, 3, 4, 5, 6, 7];
  protected readonly columns = ['code', 'name', 'department', 'hours', 'gpa'];
  protected readonly search = signal('');
  protected readonly departmentId = signal<number | null>(null);
  protected readonly programs = signal<Program[]>([]);
  protected readonly departments = signal<Department[]>([]);
  protected readonly courses = signal<Course[]>([]);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);
  protected readonly rows = computed(() =>
    this.programs().filter((p) => (this.departmentId() === null || p.departmentId === this.departmentId()) && matches(this.search(), p.code, p.name)),
  );

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Program | null>(null);
  protected readonly saving = signal(false);
  protected readonly plan = signal<StudyPlanCourse[]>([]);
  /** Graduates ordered by GPA (bylaw art. 12); null until asked for. */
  protected readonly ranking = signal<RankingEntry[] | null>(null);
  protected readonly rankingLoading = signal(false);
  protected readonly planByLevel = computed<PlanLevel[]>(() =>
    this.levels
      .map((level) => {
        const courses = this.plan().filter((c) => c.recommendedLevel === level).sort((a, b) => a.courseCode.localeCompare(b.courseCode));
        return { level, courses, hours: courses.reduce((sum, c) => sum + c.creditHours, 0) };
      })
      .filter((l) => l.courses.length > 0),
  );
  protected readonly planHours = computed(() => {
    let mandatory = 0;
    let elective = 0;
    for (const c of this.plan()) {
      if (c.category === 'Mandatory') mandatory += c.creditHours;
      else elective += c.creditHours;
    }
    return { mandatory, elective };
  });
  protected readonly planCandidates = computed(() => {
    const taken = new Set(this.plan().map((c) => c.courseId));
    return this.courses().filter((c) => !taken.has(c.id));
  });

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    code: ['', [Validators.required, Validators.maxLength(20)]],
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    departmentId: [null as number | null, Validators.required],
    requiredCreditHours: [136, [Validators.required, Validators.min(1), Validators.max(400)]],
    requiredElectiveHours: [12, [Validators.required, Validators.min(0), Validators.max(400)]],
    minimumGraduationGpa: [2, [Validators.required, Validators.min(0), Validators.max(4)]],
    scienceTrackMathCourseId: [null as number | null],
  });
  protected readonly planForm = this.fb.group({
    courseId: [null as number | null, Validators.required],
    category: ['Mandatory' as CourseCategory],
    recommendedLevel: [1],
  });

  constructor() {
    effect(() => this.departmentId.set(Number(this.department()) || null));
  }

  ngOnInit(): void {
    this.api.departments().subscribe({ next: (d) => this.departments.set(d), error: () => undefined });
    this.api.allCourses().subscribe({ next: (c) => this.courses.set(c), error: () => undefined });
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.api.programs().subscribe({
      next: (programs) => {
        this.programs.set(programs);
        this.loading.set(false);
      },
      error: (e: unknown) => {
        this.loading.set(false);
        this.failed.set(true);
        this.notify.error(e);
      },
    });
  }

  protected open(program: Program | null): void {
    this.editing.set(program);
    this.form.reset({
      code: program?.code ?? '',
      name: program?.name ?? '',
      departmentId: program?.departmentId ?? this.departmentId(),
      requiredCreditHours: program?.requiredCreditHours ?? 136,
      requiredElectiveHours: program?.requiredElectiveHours ?? 12,
      minimumGraduationGpa: program?.minimumGraduationGpa ?? 2,
      scienceTrackMathCourseId: program?.scienceTrackMathCourseId ?? null,
    });
    this.ranking.set(null);
    this.planForm.reset({ courseId: null, category: 'Mandatory', recommendedLevel: 1 });
    this.plan.set([]);
    if (program) this.loadPlan(program.id);
    this.panelOpen.set(true);
  }

  protected close(): void {
    this.panelOpen.set(false);
    this.editing.set(null);
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const request: ProgramRequest = { ...value, code: value.code.trim().toUpperCase(), name: value.name.trim(), departmentId: value.departmentId! };
    const existing = this.editing();
    runRequest(this.saving, this.notify, existing ? this.api.updateProgram(existing.id, request) : this.api.createProgram(request), (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.editing.set(saved);
      this.load();
    });
  }

  protected remove(): void {
    const program = this.editing();
    if (!program) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('programs.deleteTitle'),
      message: this.i18n.t('programs.deleteMessage', { name: program.name }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteProgram(program.id)))
      .subscribe({
        next: () => {
          this.notify.success(this.i18n.t('common.deleted'));
          this.close();
          this.load();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }

  protected addToPlan(): void {
    const program = this.editing();
    const { courseId, category, recommendedLevel } = this.planForm.getRawValue();
    if (!program || !courseId) return;
    runRequest(this.saving, this.notify, this.api.setStudyPlanCourse(program.id, { courseId, category, recommendedLevel }), () => {
      this.planForm.reset({ courseId: null, category, recommendedLevel });
      this.loadPlan(program.id);
    });
  }

  /** Moves a course to another level or category (the API's PUT adds or updates). */
  protected updatePlanCourse(course: StudyPlanCourse, change: Partial<Pick<StudyPlanCourse, 'category' | 'recommendedLevel'>>): void {
    const program = this.editing();
    if (!program) return;
    const next = { courseId: course.courseId, category: course.category, recommendedLevel: course.recommendedLevel, ...change };
    runRequest(this.saving, this.notify, this.api.setStudyPlanCourse(program.id, next), () => this.loadPlan(program.id));
  }

  protected removeFromPlan(course: StudyPlanCourse): void {
    const program = this.editing();
    if (!program) return;
    runRequest(this.saving, this.notify, this.api.removeStudyPlanCourse(program.id, course.courseId), () =>
      this.plan.update((list) => list.filter((c) => c.courseId !== course.courseId)),
    );
  }

  protected loadRanking(programId: number): void {
    runRequest(this.rankingLoading, this.notify, this.api.ranking(programId), (list) => this.ranking.set(list));
  }

  private loadPlan(programId: number): void {
    this.api.studyPlan(programId).subscribe({ next: (p) => this.plan.set(p), error: (e: unknown) => this.notify.error(e) });
  }
}
