import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Observable } from 'rxjs';
import { Course, Semester } from '../../core/models';
import { TranslatePipe } from '../../i18n/i18n.service';

/** What a board decision asks for. Fields left out are not shown. */
export interface DecisionData {
  title: string;
  message: string;
  confirm: string;
  /** Show a semester picker with these semesters. */
  semesters?: Semester[];
  /** Show "the board accepted the excuse" (W when on, F when off). */
  excuse?: boolean;
  /** Show the course and its failed prerequisite (waivers). */
  courses?: Course[];
  /** Show the exam day and the day the excuse came in (a missed final, art. 17). */
  missedFinal?: boolean;
  /** Show the make-up final mark (out of 60). */
  finalMark?: boolean;
  /** Show the course passed elsewhere: our course, the institute, its course and the mark (art. 3). */
  transferCourses?: Course[];
  danger?: boolean;
}

export interface DecisionResult {
  semesterId: number | null;
  excuseAccepted: boolean;
  courseId: number | null;
  requiredCourseId: number | null;
  examDate: string;
  excuseSubmittedOn: string;
  final: number | null;
  institution: string;
  originalCourse: string;
  mark: number | null;
  /** The course was passed under the semester system: table 2 of art. 2 converts the mark (50% passes). */
  fromSemesterSystem: boolean;
  /** The board's decision or reason; kept in the audit log. */
  reason: string;
}

/** One dialog for every board decision the registrar records: the fields depend on the decision. */
@Component({
  selector: 'app-decision-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatSlideToggleModule,
    TranslatePipe,
  ],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content>
      <p class="message">{{ data.message }}</p>
      <form [formGroup]="form" class="fields">
        @if (data.semesters) {
          <mat-form-field>
            <mat-label>{{ 'shell.semester' | t }}</mat-label>
            <mat-select formControlName="semesterId">
              @for (s of data.semesters; track s.id) { <mat-option [value]="s.id">{{ s.name }}</mat-option> }
            </mat-select>
            @if (!data.semesters.length) { <mat-hint>{{ 'decisions.noSemesters' | t }}</mat-hint> }
            @if (form.controls.semesterId.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
          </mat-form-field>
        }
        @if (data.courses) {
          <mat-form-field>
            <mat-label>{{ 'decisions.waivedCourse' | t }}</mat-label>
            <mat-select formControlName="courseId">
              @for (c of data.courses; track c.id) { <mat-option [value]="c.id"><span class="ltr">{{ c.code }}</span> — {{ c.title }}</mat-option> }
            </mat-select>
            @if (form.controls.courseId.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'decisions.failedPrerequisite' | t }}</mat-label>
            <mat-select formControlName="requiredCourseId">
              @for (c of data.courses; track c.id) { <mat-option [value]="c.id"><span class="ltr">{{ c.code }}</span> — {{ c.title }}</mat-option> }
            </mat-select>
            @if (form.controls.requiredCourseId.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
          </mat-form-field>
        }
        @if (data.transferCourses) {
          <mat-form-field>
            <mat-label>{{ 'decisions.transferCourse' | t }}</mat-label>
            <mat-select formControlName="courseId">
              @for (c of data.transferCourses; track c.id) { <mat-option [value]="c.id"><span class="ltr">{{ c.code }}</span> — {{ c.title }}</mat-option> }
            </mat-select>
            @if (form.controls.courseId.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'decisions.institution' | t }}</mat-label>
            <input matInput formControlName="institution" />
            @if (form.controls.institution.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
          </mat-form-field>
          <div class="row">
            <mat-form-field>
              <mat-label>{{ 'decisions.originalCourse' | t }}</mat-label>
              <input matInput formControlName="originalCourse" />
              @if (form.controls.originalCourse.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
            </mat-form-field>
            <mat-form-field>
              <mat-label>{{ 'decisions.mark' | t }}</mat-label>
              <input matInput type="number" formControlName="mark" min="50" max="100" />
              @if (form.controls.mark.invalid) { <mat-error>{{ 'decisions.markRange' | t }}</mat-error> }
            </mat-form-field>
          </div>
          <mat-slide-toggle formControlName="fromSemesterSystem">{{ 'decisions.fromSemesterSystem' | t }}</mat-slide-toggle>
          <p class="hint">{{ 'decisions.fromSemesterSystemHint' | t }}</p>
        }
        @if (data.missedFinal) {
          <div class="row">
            <mat-form-field>
              <mat-label>{{ 'decisions.examDate' | t }}</mat-label>
              <input matInput type="date" formControlName="examDate" />
              @if (form.controls.examDate.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
            </mat-form-field>
            <mat-form-field>
              <mat-label>{{ 'decisions.excuseSubmittedOn' | t }}</mat-label>
              <input matInput type="date" formControlName="excuseSubmittedOn" />
              @if (form.controls.excuseSubmittedOn.invalid) { <mat-error>{{ 'validation.required' | t }}</mat-error> }
            </mat-form-field>
          </div>
          @if (excuseLate()) { <p class="effect bad">{{ 'decisions.excuseLate' | t }}</p> }
        }
        @if (data.finalMark) {
          <mat-form-field>
            <mat-label>{{ 'decisions.makeupMark' | t }}</mat-label>
            <input matInput type="number" formControlName="final" min="0" max="60" />
            @if (form.controls.final.invalid) { <mat-error>{{ 'decisions.finalRange' | t }}</mat-error> }
          </mat-form-field>
        }
        @if (data.excuse) {
          <mat-slide-toggle formControlName="excuseAccepted">{{ 'decisions.excuseAccepted' | t }}</mat-slide-toggle>
          <p class="effect" [class.bad]="!excuseAccepted()">{{ (excuseAccepted() ? 'decisions.givesW' : 'decisions.givesF') | t }}</p>
        }
        <mat-form-field>
          <mat-label>{{ 'decisions.reason' | t }}</mat-label>
          <textarea matInput formControlName="reason" rows="2" [placeholder]="'decisions.reasonHint' | t"></textarea>
          @if (form.controls.reason.invalid) { <mat-error>{{ 'decisions.reasonLength' | t }}</mat-error> }
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | t }}</button>
      <button mat-flat-button [class.danger]="data.danger" (click)="submit()">{{ data.confirm }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .message { margin-top: 0; }
    .fields { display: flex; flex-direction: column; }
    .row { display: flex; gap: 12px; }
    .row > * { flex: 1; min-width: 0; }
    .effect { margin: 4px 0 16px; font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .effect.bad { color: var(--mat-sys-error); }
    .danger { --mat-button-filled-container-color: var(--mat-sys-error); --mat-button-filled-label-text-color: var(--mat-sys-on-error); }
  `,
})
export class DecisionDialog {
  protected readonly data = inject<DecisionData>(MAT_DIALOG_DATA);
  private readonly ref = inject<MatDialogRef<DecisionDialog, DecisionResult>>(MatDialogRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly form = this.fb.group({
    semesterId: this.fb.control<number | null>(this.data.semesters?.length === 1 ? this.data.semesters[0].id : null,
      this.data.semesters ? Validators.required : []),
    courseId: this.fb.control<number | null>(null, this.data.courses || this.data.transferCourses ? Validators.required : []),
    requiredCourseId: this.fb.control<number | null>(null, this.data.courses ? Validators.required : []),
    excuseAccepted: this.fb.control(false),
    examDate: this.fb.control('', this.data.missedFinal ? Validators.required : []),
    excuseSubmittedOn: this.fb.control('', this.data.missedFinal ? Validators.required : []),
    final: this.fb.control<number | null>(null, this.data.finalMark ? [Validators.required, Validators.min(0), Validators.max(60)] : []),
    institution: this.fb.control('', this.data.transferCourses ? [Validators.required, Validators.maxLength(200)] : []),
    originalCourse: this.fb.control('', this.data.transferCourses ? [Validators.required, Validators.maxLength(200)] : []),
    mark: this.fb.control<number | null>(null, this.data.transferCourses ? [Validators.required, Validators.min(50), Validators.max(100)] : []),
    fromSemesterSystem: this.fb.control(false),
    reason: this.fb.control('', [Validators.required, Validators.minLength(3), Validators.maxLength(500)]),
  });
  protected readonly excuseAccepted = toSignal(this.form.controls.excuseAccepted.valueChanges, { initialValue: false });
  private readonly dates = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  /** The bylaw gives 2 days to bring the excuse; the API refuses later ones. */
  protected readonly excuseLate = computed(() => {
    const { examDate, excuseSubmittedOn } = this.dates();
    if (!examDate || !excuseSubmittedOn) return false;
    return (Date.parse(excuseSubmittedOn) - Date.parse(examDate)) / 86_400_000 > 2;
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    this.ref.close({
      ...value,
      institution: value.institution.trim(),
      originalCourse: value.originalCourse.trim(),
      reason: value.reason.trim(),
    });
  }
}

/** Opens the decision dialog; emits the filled-in decision, or undefined when cancelled. */
export function askDecision(dialog: MatDialog, data: DecisionData): Observable<DecisionResult | undefined> {
  return dialog.open<DecisionDialog, DecisionData, DecisionResult>(DecisionDialog, { data, width: '480px' }).afterClosed();
}
