import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { GradeCorrectionRequest, GradeEntry, GradeLimits } from '../../core/models';

export interface GradeCorrectionData {
  entry: GradeEntry;
  limits: GradeLimits;
}
import { TranslatePipe } from '../../i18n/i18n.service';

/** Asks for the comment sent back to the instructor when grades are returned. */
@Component({
  selector: 'app-return-grades-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'grades.returnTitle' | t }}</h2>
    <mat-dialog-content>
      <p>{{ 'grades.returnMessage' | t: { section: section } }}</p>
      <mat-form-field class="full">
        <mat-label>{{ 'grades.comment' | t }}</mat-label>
        <textarea matInput [formControl]="comment" rows="3" cdkFocusInitial></textarea>
        @if (comment.invalid) { <mat-error>{{ 'grades.commentLength' | t }}</mat-error> }
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | t }}</button>
      <button mat-flat-button (click)="submit()">{{ 'grades.return' | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `.full { width: 100%; }`,
})
export class ReturnGradesDialog {
  protected readonly section = inject<string>(MAT_DIALOG_DATA);
  private readonly ref = inject<MatDialogRef<ReturnGradesDialog, string>>(MatDialogRef);
  protected readonly comment = inject(FormBuilder).nonNullable.control('', [Validators.required, Validators.minLength(3), Validators.maxLength(500)]);

  protected submit(): void {
    if (this.comment.invalid) {
      this.comment.markAsTouched();
      return;
    }
    this.ref.close(this.comment.value.trim());
  }
}

/** Changes a published grade; the reason is kept in the audit log. */
@Component({
  selector: 'app-grade-correction-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'grades.correctTitle' | t }}</h2>
    <mat-dialog-content>
      <p>{{ entry.studentName }} · <span class="ltr">{{ entry.studentNumber }}</span></p>
      <form [formGroup]="form" class="marks">
        <mat-form-field>
          <mat-label>{{ 'grades.midterm' | t }} ({{ limits.midterm }})</mat-label>
          <input matInput type="number" formControlName="midterm" min="0" [max]="limits.midterm" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'grades.coursework' | t }} ({{ limits.coursework }})</mat-label>
          <input matInput type="number" formControlName="coursework" min="0" [max]="limits.coursework" />
        </mat-form-field>
        @if (limits.practicalExam !== null) {
          <mat-form-field>
            <mat-label>{{ 'grades.practicalExam' | t }} ({{ limits.practicalExam }})</mat-label>
            <input matInput type="number" formControlName="practicalExam" min="0" [max]="limits.practicalExam" />
          </mat-form-field>
        }
        <mat-form-field>
          <mat-label>{{ 'grades.final' | t }} ({{ limits.final }})</mat-label>
          <input matInput type="number" formControlName="final" min="0" [max]="limits.final" />
        </mat-form-field>
        @if (entry.gradeCap) { <p class="hint full">{{ 'grades.capHint' | t: { cap: entry.gradeCap } }}</p> }
        <mat-form-field class="reason">
          <mat-label>{{ 'grades.reason' | t }}</mat-label>
          <textarea matInput formControlName="reason" rows="2"></textarea>
          @if (form.controls.reason.invalid) { <mat-error>{{ 'grades.reasonLength' | t }}</mat-error> }
        </mat-form-field>
      </form>
      @if (form.invalid && form.touched) { <p class="error">{{ 'grades.marksRange' | t }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | t }}</button>
      <button mat-flat-button (click)="submit()">{{ 'common.save' | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .marks { display: grid; grid-template-columns: 1fr 1fr; gap: 0 12px; }
    .reason, .full { grid-column: 1 / -1; }
    .hint { margin: 0 0 8px; font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    .error { color: var(--mat-sys-error); font: var(--mat-sys-body-small); }
  `,
})
export class GradeCorrectionDialog {
  private readonly data = inject<GradeCorrectionData>(MAT_DIALOG_DATA);
  protected readonly entry = this.data.entry;
  protected readonly limits = this.data.limits;
  private readonly ref = inject<MatDialogRef<GradeCorrectionDialog, GradeCorrectionRequest>>(MatDialogRef);
  private readonly fb = inject(FormBuilder).nonNullable;
  private mark(value: number | null, max: number) {
    return this.fb.control(value ?? 0, [Validators.required, Validators.min(0), Validators.max(max)]);
  }
  protected readonly form = this.fb.group({
    midterm: this.mark(this.entry.midterm, this.limits.midterm),
    coursework: this.mark(this.entry.coursework, this.limits.coursework),
    practicalExam: this.mark(this.entry.practicalExam, this.limits.practicalExam ?? 0),
    final: this.mark(this.entry.final, this.limits.final),
    reason: this.fb.control('', [Validators.required, Validators.minLength(10), Validators.maxLength(500)]),
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    this.ref.close({
      ...value,
      practicalExam: this.limits.practicalExam === null ? null : value.practicalExam,
      reason: value.reason.trim(),
    });
  }
}
