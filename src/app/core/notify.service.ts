import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { I18nService } from '../i18n/i18n.service';
import { ProblemDetails } from './models';

/** Short messages at the bottom of the screen, and readable text for API errors. */
@Injectable({ providedIn: 'root' })
export class NotifyService {
  private readonly snackBar = inject(MatSnackBar);
  private readonly i18n = inject(I18nService);

  success(message: string): void {
    this.snackBar.open(message, undefined, { duration: 3000 });
  }

  error(error: unknown): void {
    this.fail(this.describe(error));
  }

  /** An error message written by the page itself. */
  fail(message: string): void {
    this.snackBar.open(message, this.i18n.t('common.close'), { duration: 8000, panelClass: 'snack-error' });
  }

  /** The API returns ProblemDetails; show its detail or validation messages. */
  describe(error: unknown): string {
    if (!(error instanceof HttpErrorResponse)) return this.i18n.t('errors.unexpected');
    if (error.status === 0) return this.i18n.t('errors.offline');
    if (error.status === 403) return this.i18n.t('errors.forbidden');
    // Server faults carry no detail worth showing; rule violations (4xx) do.
    if (error.status >= 500) return this.i18n.t('errors.server');
    const problem = error.error as ProblemDetails | null;
    if (problem?.errors) {
      const messages = Object.values(problem.errors).flat();
      if (messages.length) return messages.join(' ');
    }
    return problem?.detail ?? problem?.title ?? this.i18n.t('errors.unexpected');
  }
}
