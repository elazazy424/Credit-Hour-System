import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTableModule } from '@angular/material/table';
import { ApiService } from '../../core/api.service';
import { Semester, SemesterRequest, TERMS, Term } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { runRequest } from '../../shared/run';

type Phase = 'upcoming' | 'registration' | 'running' | 'finished';

@Component({
  selector: 'app-semesters-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatSelectModule, MatSidenavModule,
    MatTableModule, TranslatePipe,
  ],
  templateUrl: './semesters-page.html',
})
export class SemestersPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  protected readonly i18n = inject(I18nService);
  protected readonly semesterService = inject(SemesterService);

  protected readonly terms = TERMS;
  protected readonly columns = ['name', 'term', 'dates', 'registration', 'deadlines', 'phase'];
  /** The top bar already loads every semester, newest first. */
  protected readonly rows = this.semesterService.semesters;
  protected readonly today = new Date().toISOString().slice(0, 10);

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Semester | null>(null);
  protected readonly saving = signal(false);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(50)]],
    term: ['Fall' as Term, Validators.required],
    year: [new Date().getFullYear(), [Validators.required, Validators.min(2000), Validators.max(2100)]],
    startDate: ['', Validators.required],
    endDate: ['', Validators.required],
    registrationStart: ['', Validators.required],
    registrationEnd: ['', Validators.required],
    addDropDeadline: ['', Validators.required],
    withdrawDeadline: ['', Validators.required],
  });
  protected readonly empty = computed(() => this.rows().length === 0);

  protected phase(s: Semester): Phase {
    if (this.today > s.endDate) return 'finished';
    if (this.semesterService.isRegistrationOpen(s, this.today)) return 'registration';
    if (this.today >= s.startDate) return 'running';
    return 'upcoming';
  }

  protected open(semester: Semester | null): void {
    this.editing.set(semester);
    if (semester) {
      const { id: _id, ...fields } = semester;
      this.form.reset(fields);
    } else {
      this.form.reset({ name: '', term: 'Fall', year: new Date().getFullYear(), startDate: '', endDate: '', registrationStart: '',
        registrationEnd: '', addDropDeadline: '', withdrawDeadline: '' });
    }
    this.panelOpen.set(true);
  }

  protected close(): void {
    this.panelOpen.set(false);
    this.editing.set(null);
  }

  /** Suggests a name like "Fall 2026" from the term and year. */
  protected suggestName(): void {
    const { name, term, year } = this.form.getRawValue();
    if (!name.trim()) this.form.controls.name.setValue(`${term} ${year}`);
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const request: SemesterRequest = { ...this.form.getRawValue() };
    request.name = request.name.trim();
    const existing = this.editing();
    runRequest(this.saving, this.notify, existing ? this.api.updateSemester(existing.id, request) : this.api.createSemester(request), (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.editing.set(saved);
      this.semesterService.load();
    });
  }
}
