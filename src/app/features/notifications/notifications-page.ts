import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ApiService } from '../../core/api.service';
import { AppNotification } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { StudentService } from '../../core/student.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { runRequest } from '../../shared/run';

@Component({
  selector: 'app-notifications-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'nav.notifications' | t }}</h1>
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

    @for (n of items(); track n.id) {
      <div class="card notice" [class.unread]="!n.readAt">
        <div class="grow">
          <strong>{{ n.title }}</strong>
          <p>{{ n.body }}</p>
          <span class="muted">{{ i18n.date(n.createdAt) }}</span>
        </div>
        @if (!n.readAt) {
          <button mat-button (click)="markRead(n)">{{ 'notifications.markRead' | t }}</button>
        }
      </div>
    } @empty {
      @if (!busy()) { <p class="muted">{{ 'notifications.empty' | t }}</p> }
    }
  `,
  styles: `
    .notice { display: flex; gap: 12px; align-items: flex-start; }
    .notice.unread { border-inline-start: 4px solid var(--mat-sys-primary); }
    .grow { flex: 1; min-width: 0; }
    p { margin: 4px 0; }
    .muted { font: var(--mat-sys-body-small); }
  `,
})
export class NotificationsPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly student = inject(StudentService);
  protected readonly i18n = inject(I18nService);

  protected readonly busy = signal(false);
  protected readonly items = signal<AppNotification[]>([]);

  constructor() {
    runRequest(this.busy, this.notify, this.api.notifications(false), (list) =>
      this.items.set([...list].sort((a, b) => b.createdAt.localeCompare(a.createdAt))),
    );
  }

  protected markRead(n: AppNotification): void {
    this.api.markRead(n.id).subscribe({
      next: () => {
        const readAt = new Date().toISOString();
        this.items.update((list) => list.map((x) => (x.id === n.id ? { ...x, readAt } : x)));
        this.student.markRead(n.id);
      },
      error: (e: unknown) => this.notify.error(e),
    });
  }
}
