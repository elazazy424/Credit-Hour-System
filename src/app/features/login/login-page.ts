import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';

@Component({
  selector: 'app-login-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule, TranslatePipe],
  template: `
    <main class="login">
      <section class="panel">
        <div class="brand">
          <mat-icon>co_present</mat-icon>
          <div>
            <h1>{{ 'app.name' | t }}</h1>
            <p>{{ 'login.subtitle' | t }}</p>
          </div>
        </div>

        @if (busy()) {
          <mat-progress-bar mode="indeterminate" />
        }

        <form [formGroup]="form" (ngSubmit)="submit()">
          <mat-form-field appearance="outline">
            <mat-label>{{ 'login.userName' | t }}</mat-label>
            <input matInput formControlName="userName" autocomplete="username" />
            @if (form.controls.userName.hasError('required')) {
              <mat-error>{{ 'validation.required' | t }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="outline">
            <mat-label>{{ 'login.password' | t }}</mat-label>
            <input matInput [type]="showPassword() ? 'text' : 'password'" formControlName="password" autocomplete="current-password" />
            <button mat-icon-button matSuffix type="button" (click)="showPassword.set(!showPassword())"
                    [attr.aria-label]="(showPassword() ? 'login.hidePassword' : 'login.showPassword') | t">
              <mat-icon>{{ showPassword() ? 'visibility_off' : 'visibility' }}</mat-icon>
            </button>
            @if (form.controls.password.hasError('required')) {
              <mat-error>{{ 'validation.required' | t }}</mat-error>
            }
          </mat-form-field>

          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }

          <button mat-flat-button type="submit" [disabled]="busy()">{{ 'login.signIn' | t }}</button>
        </form>

        <button mat-button type="button" class="language" (click)="i18n.toggle()">
          <mat-icon>translate</mat-icon> {{ 'shell.otherLanguage' | t }}
        </button>
      </section>
    </main>
  `,
  styles: `
    .login { min-height: 100vh; display: grid; place-items: center; padding: 24px; background: var(--mat-sys-surface-container-low); }
    .panel { width: min(400px, 100%); background: var(--mat-sys-surface); border: 1px solid var(--mat-sys-outline-variant);
             border-radius: 16px; padding: 32px; display: flex; flex-direction: column; gap: 16px; }
    .brand { display: flex; gap: 12px; align-items: center; }
    .brand mat-icon { font-size: 36px; width: 36px; height: 36px; color: var(--mat-sys-primary); }
    h1 { font: var(--mat-sys-title-large); margin: 0; }
    .brand p { margin: 0; color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-medium); }
    form { display: flex; flex-direction: column; gap: 4px; }
    .error { color: var(--mat-sys-error); margin: 0 0 8px; font: var(--mat-sys-body-medium); }
    .language { align-self: center; }
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly notify = inject(NotifyService);
  protected readonly i18n = inject(I18nService);

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly showPassword = signal(false);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    userName: ['', Validators.required],
    password: ['', Validators.required],
  });

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    const { userName, password } = this.form.getRawValue();
    this.auth.login(userName, password).subscribe({
      next: () => {
        this.busy.set(false);
        if (!this.auth.isInstructor()) {
          this.error.set(this.i18n.t('login.instructorsOnly'));
          this.auth.logout();
          return;
        }
        const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
        void this.router.navigateByUrl(returnUrl && returnUrl.startsWith('/') && !returnUrl.startsWith('//') ? returnUrl : '/');
      },
      error: (err: unknown) => {
        this.busy.set(false);
        this.error.set(err instanceof HttpErrorResponse && err.status === 400 ? this.i18n.t('login.failed') : this.notify.describe(err));
      },
    });
  }
}
