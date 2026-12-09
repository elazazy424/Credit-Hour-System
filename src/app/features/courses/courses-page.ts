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
import { Router } from '@angular/router';
import { Observable, filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Course, CourseRequest, Department, RequisiteType } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { ListState } from '../../shared/list-state';

interface CourseFilter {
  search: string;
  departmentId: number | null;
  isActive: boolean | null;
  page: number;
  pageSize: number;
}

@Component({
  selector: 'app-courses-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule,
    MatProgressBarModule, MatSelectModule, MatSidenavModule, MatSlideToggleModule, MatTableModule, MatTooltipModule, TranslatePipe,
  ],
  templateUrl: './courses-page.html',
})
export class CoursesPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18nService);

  /** ?edit=12 opens that course (used by Ctrl+K search). */
  readonly edit = input<string>();

  protected readonly columns = ['code', 'title', 'creditHours', 'department', 'requisites', 'status'];
  protected readonly filter = signal<CourseFilter>({ search: '', departmentId: null, isActive: null, page: 1, pageSize: 20 });
  protected readonly list = new ListState(this.filter, (f) => this.api.courses(f));
  protected readonly departments = signal<Department[]>([]);
  protected readonly allCourses = signal<Course[]>([]);

  // Side panel
  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Course | null>(null);
  protected readonly saving = signal(false);
  /** Courses this one can continue (art. 22): any other course. */
  protected readonly continuesCandidates = computed(() => this.allCourses().filter((c) => c.id !== this.editing()?.id));
  protected readonly requisiteCandidates = computed(() => {
    const course = this.editing();
    if (!course) return [];
    const taken = new Set(course.requisites.map((r) => r.courseId));
    return this.allCourses().filter((c) => c.id !== course.id && !taken.has(c.id));
  });

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    code: ['', [Validators.required, Validators.maxLength(10)]],
    title: ['', [Validators.required, Validators.maxLength(200)]],
    description: [''],
    creditHours: [3, [Validators.required, Validators.min(0), Validators.max(12)]],
    departmentId: [null as number | null, Validators.required],
    isActive: [true],
    hasPracticalExam: [false],
    lectureHours: [2, [Validators.required, Validators.min(0), Validators.max(10)]],
    exerciseHours: [0, [Validators.required, Validators.min(0), Validators.max(10)]],
    practicalHours: [0, [Validators.required, Validators.min(0), Validators.max(10)]],
    isPassFail: [false],
    minimumEarnedHours: [null as number | null, [Validators.min(0), Validators.max(400)]],
    isHumanities: [false],
    continuesCourseId: [null as number | null],
  });
  protected readonly requisiteForm = this.fb.group({
    requiredCourseId: [null as number | null, Validators.required],
    type: ['Prerequisite' as RequisiteType],
  });

  ngOnInit(): void {
    this.api.departments().subscribe({ next: (d) => this.departments.set(d), error: (e: unknown) => this.notify.error(e) });
    this.loadAllCourses();
  }

  constructor() {
    // React to ?edit= changes too: Ctrl+K can link here while the page is already open.
    effect(() => {
      const id = Number(this.edit());
      if (id) untracked(() => this.api.course(id).subscribe({ next: (c) => this.open(c), error: (e: unknown) => this.notify.error(e) }));
    });
  }

  protected setFilter(change: Partial<CourseFilter>): void {
    this.filter.update((f) => ({ ...f, page: 1, ...change }));
  }

  protected onPage(event: PageEvent): void {
    this.filter.update((f) => ({ ...f, page: event.pageIndex + 1, pageSize: event.pageSize }));
  }

  protected open(course: Course | null): void {
    this.editing.set(course);
    this.form.reset({
      code: course?.code ?? '',
      title: course?.title ?? '',
      description: course?.description ?? '',
      creditHours: course?.creditHours ?? 3,
      departmentId: course?.departmentId ?? this.filter().departmentId,
      isActive: course?.isActive ?? true,
      hasPracticalExam: course?.hasPracticalExam ?? false,
      lectureHours: course?.lectureHours ?? 2,
      exerciseHours: course?.exerciseHours ?? 0,
      practicalHours: course?.practicalHours ?? 0,
      isPassFail: course?.isPassFail ?? false,
      minimumEarnedHours: course?.minimumEarnedHours ?? null,
      isHumanities: course?.isHumanities ?? false,
      continuesCourseId: course?.continuesCourseId ?? null,
    });
    this.requisiteForm.reset({ requiredCourseId: null, type: 'Prerequisite' });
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
    const value = this.form.getRawValue();
    const request: CourseRequest = {
      ...value,
      code: value.code.trim().toUpperCase(),
      description: value.description.trim() || null,
      departmentId: value.departmentId!,
    };
    const existing = this.editing();
    this.run(existing ? this.api.updateCourse(existing.id, request) : this.api.createCourse(request), (course) => {
      this.notify.success(this.i18n.t(existing ? 'common.saved' : 'courses.created', { code: course.code }));
      this.editing.set(course);
      this.list.reload();
      this.loadAllCourses();
    });
  }

  protected remove(): void {
    const course = this.editing();
    if (!course) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('courses.deleteTitle'),
      message: this.i18n.t('courses.deleteMessage', { code: course.code }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteCourse(course.id)))
      .subscribe({
        next: () => {
          this.notify.success(this.i18n.t('common.deleted'));
          this.close();
          this.list.reload();
          this.loadAllCourses();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }

  protected addRequisite(): void {
    const course = this.editing();
    const { requiredCourseId, type } = this.requisiteForm.getRawValue();
    if (!course || !requiredCourseId) return;
    this.run(this.api.addRequisite(course.id, requiredCourseId, type), (updated) => {
      this.editing.set(updated);
      this.requisiteForm.reset({ requiredCourseId: null, type: 'Prerequisite' });
      this.list.reload();
    });
  }

  protected removeRequisite(requiredCourseId: number): void {
    const course = this.editing();
    if (!course) return;
    this.run(this.api.removeRequisite(course.id, requiredCourseId), () => {
      this.editing.set({ ...course, requisites: course.requisites.filter((r) => r.courseId !== requiredCourseId) });
      this.list.reload();
    });
  }

  private run<T>(request: Observable<T>, done: (result: T) => void): void {
    this.saving.set(true);
    request.subscribe({
      next: (result) => {
        this.saving.set(false);
        done(result);
      },
      error: (e: unknown) => {
        this.saving.set(false);
        this.notify.error(e);
      },
    });
  }

  private loadAllCourses(): void {
    this.api.allCourses().subscribe({ next: (list) => this.allCourses.set(list), error: () => undefined });
  }
}
