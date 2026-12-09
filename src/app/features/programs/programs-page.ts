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
import { Course, CourseCategory, Department, Program, ProgramRequest, RankingEntry, RequirementGroup, StudyPlanCourse } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { matches, runRequest } from '../../shared/run';

interface PlanSemester {
  /** 1 or 2; null for courses taken any time (electives, the summer training). */
  semester: number | null;
  courses: StudyPlanCourse[];
  hours: number;
}

/** Where a course sits in the plan. */
interface PlanPlacement {
  category: CourseCategory;
  recommendedLevel: number;
  recommendedSemester: number | null;
  requirementGroupId: number | null;
}

interface PlanLevel {
  level: number;
  semesters: PlanSemester[];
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
    .semester { font: var(--mat-sys-label-medium); color: var(--mat-sys-on-surface-variant); margin: 6px 0 2px; }
    .group-row { display: flex; align-items: center; gap: 8px; padding: 4px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .group-row .name { flex: 1; min-width: 0; }
    .group-row .hours { font-variant-numeric: tabular-nums; white-space: nowrap; }
    /* The study plan and its groups need more room than the other edit panels. */
    .edit-drawer.wide { width: min(600px, 100%); }
    .requisite .ltr { white-space: nowrap; min-width: 56px; }
    .requisite .name { min-width: 0; }
    .requisite .group { display: block; color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-label-small); }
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
  protected readonly semesterChoices = [1, 2];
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
  /** The suggested plan: each level, then its first and second semester, then courses taken any time. */
  protected readonly planByLevel = computed<PlanLevel[]>(() =>
    this.levels
      .map((level) => {
        const inLevel = this.plan().filter((c) => c.recommendedLevel === level);
        const semesters = [1, 2, null]
          .map((semester) => {
            const courses = inLevel.filter((c) => (c.recommendedSemester ?? null) === semester).sort((a, b) => a.courseCode.localeCompare(b.courseCode));
            return { semester, courses, hours: courses.reduce((sum, c) => sum + c.creditHours, 0) };
          })
          .filter((s) => s.courses.length > 0);
        return { level, semesters, hours: inLevel.reduce((sum, c) => sum + c.creditHours, 0) };
      })
      .filter((l) => l.semesters.length > 0),
  );
  /** Requirement groups (bylaw part 2: e.g. humanities 12, electives 21) with the plan's hours in each. */
  protected readonly groups = signal<RequirementGroup[]>([]);
  protected readonly editingGroup = signal<RequirementGroup | null>(null);
  protected readonly groupsTotal = computed(() => this.groups().reduce((sum, g) => sum + g.requiredHours, 0));
  /** The plan course being changed in the plan form (it stays in the course list). */
  protected readonly planEditing = signal<number | null>(null);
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
    const editing = this.planEditing();
    return this.courses().filter((c) => !taken.has(c.id) || c.id === editing);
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
    recommendedSemester: [null as number | null],
    requirementGroupId: [null as number | null],
  });
  protected readonly groupForm = this.fb.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(100)]],
    requiredHours: [3, [Validators.required, Validators.min(0), Validators.max(400)]],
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
    this.resetPlanForm();
    this.resetGroupForm();
    this.plan.set([]);
    this.groups.set([]);
    if (program) {
      this.loadPlan(program.id);
      this.loadGroups(program.id);
    }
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

  /** Adds a course to the plan, or saves the one being changed (the API's PUT adds or updates). */
  protected addToPlan(): void {
    const program = this.editing();
    const value = this.planForm.getRawValue();
    if (!program || !value.courseId) return;
    const request = { ...value, courseId: value.courseId };
    runRequest(this.saving, this.notify, this.api.setStudyPlanCourse(program.id, request), () => {
      this.resetPlanForm({ category: value.category, recommendedLevel: value.recommendedLevel, recommendedSemester: value.recommendedSemester, requirementGroupId: value.requirementGroupId });
      this.loadPlan(program.id);
      this.loadGroups(program.id);
    });
  }

  /** Loads a plan course into the form to change its category, level, semester or group. */
  protected editPlanCourse(course: StudyPlanCourse): void {
    this.planEditing.set(course.courseId);
    this.planForm.reset({
      courseId: course.courseId, category: course.category, recommendedLevel: course.recommendedLevel,
      recommendedSemester: course.recommendedSemester, requirementGroupId: course.requirementGroupId,
    });
  }

  protected resetPlanForm(keep: Partial<PlanPlacement> = {}): void {
    this.planEditing.set(null);
    this.planForm.reset({ courseId: null, category: 'Mandatory', recommendedLevel: 1, recommendedSemester: null, requirementGroupId: null, ...keep });
  }

  /** Switches a course between mandatory and elective, keeping its level, semester and group. */
  protected updatePlanCourse(course: StudyPlanCourse, change: Partial<Pick<StudyPlanCourse, 'category' | 'recommendedLevel'>>): void {
    const program = this.editing();
    if (!program) return;
    const next = {
      courseId: course.courseId, category: course.category, recommendedLevel: course.recommendedLevel,
      recommendedSemester: course.recommendedSemester, requirementGroupId: course.requirementGroupId, ...change,
    };
    runRequest(this.saving, this.notify, this.api.setStudyPlanCourse(program.id, next), () => this.loadPlan(program.id));
  }

  protected editGroup(group: RequirementGroup): void {
    this.editingGroup.set(group);
    this.groupForm.reset({ name: group.name, requiredHours: group.requiredHours });
  }

  protected resetGroupForm(): void {
    this.editingGroup.set(null);
    this.groupForm.reset({ name: '', requiredHours: 3 });
  }

  protected saveGroup(): void {
    const program = this.editing();
    if (!program) return;
    if (this.groupForm.invalid) {
      this.groupForm.markAllAsTouched();
      return;
    }
    const value = this.groupForm.getRawValue();
    const existing = this.editingGroup();
    const request = {
      name: value.name.trim(), requiredHours: value.requiredHours,
      sortOrder: existing?.sortOrder ?? Math.max(0, ...this.groups().map((g) => g.sortOrder)) + 1,
    };
    const call = existing ? this.api.updateRequirementGroup(program.id, existing.id, request) : this.api.createRequirementGroup(program.id, request);
    runRequest(this.saving, this.notify, call, () => {
      this.resetGroupForm();
      this.loadGroups(program.id);
      this.loadPlan(program.id);
    });
  }

  protected removeGroup(group: RequirementGroup): void {
    const program = this.editing();
    if (!program) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('programs.deleteGroupTitle'),
      message: this.i18n.t('programs.deleteGroupMessage', { name: group.name }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteRequirementGroup(program.id, group.id)))
      .subscribe({
        next: () => {
          this.resetGroupForm();
          this.loadGroups(program.id);
          this.loadPlan(program.id);
        },
        error: (e: unknown) => this.notify.error(e),
      });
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

  private loadGroups(programId: number): void {
    this.api.requirementGroups(programId).subscribe({ next: (g) => this.groups.set(g), error: (e: unknown) => this.notify.error(e) });
  }

  private loadPlan(programId: number): void {
    this.api.studyPlan(programId).subscribe({ next: (p) => this.plan.set(p), error: (e: unknown) => this.notify.error(e) });
  }
}
