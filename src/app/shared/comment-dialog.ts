import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Observable } from 'rxjs';
import { TranslatePipe } from '../i18n/i18n.service';

export interface CommentData {
  title: string;
  label: string;
  confirm: string;
  /** The API's minimum length for the comment. */
  minLength: number;
}

/** Asks for a short reason (rejecting a registration, returning a grade sheet). */
@Component({
  selector: 'app-comment-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content>
      <mat-form-field class="field">
        <mat-label>{{ data.label }}</mat-label>
        <textarea matInput dir="auto" rows="3" maxlength="500" [value]="text()" (input)="text.set($any($event.target).value)" cdkFocusInitial></textarea>
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button [mat-dialog-close]="null">{{ 'common.cancel' | t }}</button>
      <button mat-flat-button [mat-dialog-close]="text().trim()" [disabled]="text().trim().length < data.minLength">{{ data.confirm }}</button>
    </mat-dialog-actions>
  `,
  styles: `.field { width: 100%; margin-top: 4px; }`,
})
export class CommentDialog {
  protected readonly data = inject<CommentData>(MAT_DIALOG_DATA);
  protected readonly text = signal('');
}

/** Emits the comment, or null/undefined when cancelled. */
export function commentDialog(dialog: MatDialog, data: CommentData): Observable<string | null | undefined> {
  return dialog.open<CommentDialog, CommentData, string | null>(CommentDialog, { data, width: '440px' }).afterClosed();
}
