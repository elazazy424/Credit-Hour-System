import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { GradeCorrectionRequest, GradeEntry } from '../../core/models';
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
          <mat-label>{{ 'grades.midterm' | t }} (10)</mat-label>
          <input matInput type="number" formControlName="midterm" min="0" max="10" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'grades.coursework' | t }} (20)</mat-label>
          <input matInput type="number" formControlName="coursework" min="0" max="20" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'grades.preFinal' | t }} (10)</mat-label>
          <input matInput type="number" formControlName="preFinal" min="0" max="10" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'grades.final' | t }} (60)</mat-label>
          <input matInput type="number" formControlName="final" min="0" max="60" />
        </mat-form-field>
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
    .reason { grid-column: 1 / -1; }
    .error { color: var(--mat-sys-error); font: var(--mat-sys-body-small); }
  `,
})
export class GradeCorrectionDialog {
  protected readonly entry = inject<GradeEntry>(MAT_DIALOG_DATA);
  private readonly ref = inject<MatDialogRef<GradeCorrectionDialog, GradeCorrectionRequest>>(MatDialogRef);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    midterm: [this.entry.midterm ?? 0, [Validators.required, Validators.min(0), Validators.max(10)]],
    coursework: [this.entry.coursework ?? 0, [Validators.required, Validators.min(0), Validators.max(20)]],
    preFinal: [this.entry.preFinal ?? 0, [Validators.required, Validators.min(0), Validators.max(10)]],
    final: [this.entry.final ?? 0, [Validators.required, Validators.min(0), Validators.max(60)]],
    reason: ['', [Validators.required, Validators.minLength(10), Validators.maxLength(500)]],
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    this.ref.close({ ...value, reason: value.reason.trim() });
  }
}
