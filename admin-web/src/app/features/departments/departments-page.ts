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
import { RouterLink } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Department, DepartmentRequest, Faculty, Instructor } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { matches, runRequest } from '../../shared/run';

@Component({
  selector: 'app-departments-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule,
    MatSelectModule, MatSidenavModule, MatTableModule, TranslatePipe,
  ],
  templateUrl: './departments-page.html',
})
export class DepartmentsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);

  /** ?faculty=2 filters to one faculty (linked from the faculties page). */
  readonly faculty = input<string>();

  protected readonly columns = ['code', 'name', 'faculty', 'head', 'links'];
  protected readonly search = signal('');
  protected readonly facultyId = signal<number | null>(null);
  protected readonly departments = signal<Department[]>([]);
  protected readonly faculties = signal<Faculty[]>([]);
  protected readonly instructors = signal<Instructor[]>([]);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);
  protected readonly rows = computed(() =>
    this.departments().filter(
      (d) => (this.facultyId() === null || d.facultyId === this.facultyId()) && matches(this.search(), d.code, d.name, d.headInstructorName),
    ),
  );

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Department | null>(null);
  protected readonly saving = signal(false);
  /** The head must teach in the department. */
  protected readonly headCandidates = computed(() => {
    const id = this.editing()?.id;
    return id ? this.instructors().filter((i) => i.departmentId === id) : [];
  });
  protected readonly form = inject(FormBuilder).nonNullable.group({
    code: ['', [Validators.required, Validators.maxLength(10)]],
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    facultyId: [null as number | null, Validators.required],
    headInstructorId: [null as number | null],
  });

  constructor() {
    effect(() => {
      const id = Number(this.faculty());
      this.facultyId.set(id || null);
    });
  }

  ngOnInit(): void {
    this.api.faculties().subscribe({ next: (f) => this.faculties.set(f), error: () => undefined });
    this.api.allInstructors().subscribe({ next: (list) => this.instructors.set(list), error: () => undefined });
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.api.departments().subscribe({
      next: (departments) => {
        this.departments.set(departments);
        this.loading.set(false);
      },
      error: (e: unknown) => {
        this.loading.set(false);
        this.failed.set(true);
        this.notify.error(e);
      },
    });
  }

  protected open(department: Department | null): void {
    this.editing.set(department);
    this.form.reset({
      code: department?.code ?? '',
      name: department?.name ?? '',
      facultyId: department?.facultyId ?? this.facultyId(),
      headInstructorId: department?.headInstructorId ?? null,
    });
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
    const request: DepartmentRequest = {
      code: value.code.trim().toUpperCase(),
      name: value.name.trim(),
      facultyId: value.facultyId!,
      headInstructorId: value.headInstructorId,
    };
    const existing = this.editing();
    runRequest(this.saving, this.notify, existing ? this.api.updateDepartment(existing.id, request) : this.api.createDepartment(request), (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.editing.set(saved);
      this.load();
    });
  }

  protected remove(): void {
    const department = this.editing();
    if (!department) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('departments.deleteTitle'),
      message: this.i18n.t('departments.deleteMessage', { name: department.name }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteDepartment(department.id)))
      .subscribe({
        next: () => {
          this.notify.success(this.i18n.t('common.deleted'));
          this.close();
          this.load();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }
}
