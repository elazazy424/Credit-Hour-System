import { ChangeDetectionStrategy, Component, OnInit, effect, inject, input, signal } from '@angular/core';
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
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Department, INSTRUCTOR_RANKS, Instructor, InstructorRank, InstructorRequest } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { ListState } from '../../shared/list-state';
import { runRequest } from '../../shared/run';

interface InstructorFilter {
  search: string;
  departmentId: number | null;
  page: number;
  pageSize: number;
}

@Component({
  selector: 'app-instructors-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule,
    MatProgressBarModule, MatSelectModule, MatSidenavModule, MatTableModule, TranslatePipe,
  ],
  templateUrl: './instructors-page.html',
})
export class InstructorsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);

  /** ?department=3 filters to one department (linked from the departments page). */
  readonly department = input<string>();

  protected readonly ranks = INSTRUCTOR_RANKS;
  protected readonly columns = ['name', 'email', 'rank', 'department', 'links'];
  protected readonly filter = signal<InstructorFilter>({ search: '', departmentId: null, page: 1, pageSize: 20 });
  protected readonly list = new ListState(this.filter, (f) => this.api.instructors(f));
  protected readonly departments = signal<Department[]>([]);

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Instructor | null>(null);
  protected readonly saving = signal(false);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    rank: ['Lecturer' as InstructorRank, Validators.required],
    departmentId: [null as number | null, Validators.required],
  });

  constructor() {
    effect(() => {
      const id = Number(this.department()) || null;
      this.filter.update((f) => ({ ...f, departmentId: id, page: 1 }));
    });
  }

  ngOnInit(): void {
    this.api.departments().subscribe({ next: (d) => this.departments.set(d), error: () => undefined });
  }

  protected setFilter(change: Partial<InstructorFilter>): void {
    this.filter.update((f) => ({ ...f, page: 1, ...change }));
  }

  protected onPage(event: PageEvent): void {
    this.filter.update((f) => ({ ...f, page: event.pageIndex + 1, pageSize: event.pageSize }));
  }

  protected open(instructor: Instructor | null): void {
    this.editing.set(instructor);
    this.form.reset({
      fullName: instructor?.fullName ?? '',
      email: instructor?.email ?? '',
      rank: instructor?.rank ?? 'Lecturer',
      departmentId: instructor?.departmentId ?? this.filter().departmentId,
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
    const request: InstructorRequest = { ...value, fullName: value.fullName.trim(), email: value.email.trim(), departmentId: value.departmentId! };
    const existing = this.editing();
    runRequest(this.saving, this.notify, existing ? this.api.updateInstructor(existing.id, request) : this.api.createInstructor(request), (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.editing.set(saved);
      this.list.reload();
    });
  }

  protected remove(): void {
    const instructor = this.editing();
    if (!instructor) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('instructors.deleteTitle'),
      message: this.i18n.t('instructors.deleteMessage', { name: instructor.fullName }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteInstructor(instructor.id)))
      .subscribe({
        next: () => {
          this.notify.success(this.i18n.t('common.deleted'));
          this.close();
          this.list.reload();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }
}
