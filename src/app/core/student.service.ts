import { Injectable, computed, inject, signal } from '@angular/core';
import { ApiService } from './api.service';
import { AuthService } from './auth.service';
import { AppNotification, StudentDetails } from './models';

/** The signed-in student's profile and unread notifications, loaded once by the shell and shared by the pages. */
@Injectable({ providedIn: 'root' })
export class StudentService {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  readonly details = signal<StudentDetails | null>(null);
  readonly unread = signal<AppNotification[]>([]);
  readonly unreadCount = computed(() => this.unread().length);

  load(): void {
    this.api.me().subscribe({ next: (d) => this.details.set(d), error: () => undefined });
    this.loadUnread();
  }

  loadUnread(): void {
    if (!this.auth.isStudent()) return;
    this.api.notifications(true).subscribe({ next: (n) => this.unread.set(n), error: () => undefined });
  }

  markRead(id: number): void {
    this.unread.update((list) => list.filter((n) => n.id !== id));
  }
}
