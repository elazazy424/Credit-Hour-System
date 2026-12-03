import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { filter, forkJoin, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Department, Faculty } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { matches, runRequest } from '../../shared/run';

@Component({
  selector: 'app-faculties-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule,
    MatSidenavModule, MatTableModule, TranslatePipe,
  ],
  templateUrl: './faculties-page.html',
})
export class FacultiesPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);

  protected readonly columns = ['code', 'name', 'departments'];
  protected readonly search = signal('');
  protected readonly faculties = signal<Faculty[]>([]);
  protected readonly departments = signal<Department[]>([]);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);
  protected readonly rows = computed(() => this.faculties().filter((f) => matches(this.search(), f.code, f.name)));
  protected readonly departmentCount = computed(() => {
    const counts = new Map<number, number>();
    for (const d of this.departments()) counts.set(d.facultyId, (counts.get(d.facultyId) ?? 0) + 1);
    return counts;
  });

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Faculty | null>(null);
  protected readonly saving = signal(false);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    code: ['', [Validators.required, Validators.maxLength(10)]],
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.failed.set(false);
    forkJoin({ faculties: this.api.faculties(), departments: this.api.departments() }).subscribe({
      next: ({ faculties, departments }) => {
        this.faculties.set(faculties);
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

  protected open(faculty: Faculty | null): void {
    this.editing.set(faculty);
    this.form.reset({ code: faculty?.code ?? '', name: faculty?.name ?? '' });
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
    const request = { code: value.code.trim().toUpperCase(), name: value.name.trim() };
    const existing = this.editing();
    runRequest(this.saving, this.notify, existing ? this.api.updateFaculty(existing.id, request) : this.api.createFaculty(request), (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.editing.set(saved);
      this.load();
    });
  }

  protected remove(): void {
    const faculty = this.editing();
    if (!faculty) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('faculties.deleteTitle'),
      message: this.i18n.t('faculties.deleteMessage', { name: faculty.name }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteFaculty(faculty.id)))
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
