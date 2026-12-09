import { ChangeDetectionStrategy, Component, OnInit, effect, inject, input, signal, untracked } from '@angular/core';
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
import { Router } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import {
  AcademicStanding, Instructor, Program, STANDINGS, STUDENT_STATUSES, Student, StudentDetails, StudentRequest, SecondaryTrack, StudentStatus,
} from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { ListState } from '../../shared/list-state';
import { StudentDecisions } from './student-decisions';

interface StudentFilter {
  search: string;
  programId: number | null;
  status: StudentStatus | null;
  standing: AcademicStanding | null;
  page: number;
  pageSize: number;
}

@Component({
  selector: 'app-students-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule,
    MatProgressBarModule, MatSelectModule, MatSidenavModule, MatSlideToggleModule, MatTableModule, StudentDecisions, TranslatePipe,
  ],
  templateUrl: './students-page.html',
})
export class StudentsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18nService);

  /** ?edit=3 opens that student; ?standing=FinalWarning pre-filters (links from the dashboard). */
  readonly edit = input<string>();
  readonly standing = input<string>();

  protected readonly statuses = STUDENT_STATUSES;
  protected readonly standings = STANDINGS;
  protected readonly columns = ['studentNumber', 'fullName', 'program', 'advisor', 'gpa', 'hours', 'standing', 'status'];
  protected readonly filter = signal<StudentFilter>({ search: '', programId: null, status: null, standing: null, page: 1, pageSize: 20 });
  protected readonly list = new ListState(this.filter, (f) => this.api.students(f));
  protected readonly programs = signal<Program[]>([]);
  protected readonly advisors = signal<Instructor[]>([]);

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<StudentDetails | null>(null);
  protected readonly saving = signal(false);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    studentNumber: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(20)]],
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    email: ['', [Validators.required, Validators.email]],
    nationalId: [''],
    dateOfBirth: [''],
    phone: [''],
    programId: [null as number | null, Validators.required],
    advisorId: [null as number | null],
    admissionYear: [new Date().getFullYear(), [Validators.required, Validators.min(2000), Validators.max(2100)]],
    status: ['Active' as StudentStatus, Validators.required],
    secondaryTrack: ['Mathematics' as SecondaryTrack],
    isAuditor: [false],
    failedAtPreviousInstitution: [false],
  });

  constructor() {
    // React to the query string, not just the first visit: Ctrl+K can link here while the page is open.
    effect(() => {
      const standing = this.standing();
      const valid = standing && (STANDINGS as string[]).includes(standing) ? (standing as AcademicStanding) : null;
      untracked(() => this.setFilter({ standing: valid }));
    });
    effect(() => {
      const id = Number(this.edit());
      if (id) untracked(() => this.openById(id));
    });
  }

  ngOnInit(): void {
    this.api.programs().subscribe({ next: (p) => this.programs.set(p), error: (e: unknown) => this.notify.error(e) });
    this.api.allInstructors().subscribe({ next: (list) => this.advisors.set(list), error: () => undefined });
  }

  protected setFilter(change: Partial<StudentFilter>): void {
    this.filter.update((f) => ({ ...f, page: 1, ...change }));
  }

  protected onPage(event: PageEvent): void {
    this.filter.update((f) => ({ ...f, page: event.pageIndex + 1, pageSize: event.pageSize }));
  }

  protected standingClass(standing: AcademicStanding): string {
    return standing === 'Good' || standing === 'DeansList' ? 'good' : standing === 'Probation' || standing === 'FinalWarning' ? 'warn' : standing === 'Dismissed' ? 'bad' : '';
  }

  protected openNew(): void {
    this.editing.set(null);
    this.form.reset({
      studentNumber: '', fullName: '', email: '', nationalId: '', dateOfBirth: '', phone: '',
      programId: this.filter().programId, advisorId: null, admissionYear: new Date().getFullYear(), status: 'Active',
      secondaryTrack: 'Mathematics', isAuditor: false, failedAtPreviousInstitution: false,
    });
    this.panelOpen.set(true);
  }

  /** Opens a student with the full record (national ID, birth date, holds), which the list leaves out. */
  protected openById(id: number): void {
    this.api.student(id).subscribe({
      next: (details) => {
        const s = details.summary;
        this.editing.set(details);
        this.form.reset({
          studentNumber: s.studentNumber, fullName: s.fullName, email: s.email, nationalId: details.nationalId ?? '',
          dateOfBirth: details.dateOfBirth ?? '', phone: s.phone ?? '', programId: s.programId, advisorId: s.advisorId,
          admissionYear: s.admissionYear, status: s.status, secondaryTrack: s.secondaryTrack, isAuditor: s.isAuditor,
          failedAtPreviousInstitution: s.failedAtPreviousInstitution,
        });
        this.panelOpen.set(true);
      },
      error: (e: unknown) => this.notify.error(e),
    });
  }

  /** After a board decision: the GPA, standing and status may have changed. */
  protected refresh(id: number): void {
    this.list.reload();
    this.api.student(id).subscribe({ next: (details) => this.editing.set(details), error: (e: unknown) => this.notify.error(e) });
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
    const v = this.form.getRawValue();
    const request: StudentRequest = {
      ...v,
      studentNumber: v.studentNumber.trim(),
      fullName: v.fullName.trim(),
      email: v.email.trim(),
      nationalId: v.nationalId.trim() || null,
      dateOfBirth: v.dateOfBirth || null,
      phone: v.phone.trim() || null,
      programId: v.programId!,
    };
    const existing = this.editing();
    this.saving.set(true);
    (existing ? this.api.updateStudent(existing.summary.id, request) : this.api.createStudent(request)).subscribe({
      next: (student: Student) => {
        this.saving.set(false);
        this.notify.success(this.i18n.t(existing ? 'common.saved' : 'students.created', { number: student.studentNumber }));
        this.list.reload();
        this.openById(student.id);
      },
      error: (e: unknown) => {
        this.saving.set(false);
        this.notify.error(e);
      },
    });
  }

  protected remove(): void {
    const details = this.editing();
    if (!details) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('students.deleteTitle'),
      message: this.i18n.t('students.deleteMessage', { name: details.summary.fullName }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteStudent(details.summary.id)))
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
