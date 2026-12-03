import { Injectable, computed, inject, signal } from '@angular/core';
import { ApiService } from './api.service';
import { AuthService } from './auth.service';
import { AppNotification, Department, Instructor } from './models';

/**
 * Who the signed-in instructor is: their rank (teaching assistants can't submit grades), the departments
 * they head (they review those grade sheets), and their unread notifications. Loaded once by the shell.
 */
@Injectable({ providedIn: 'root' })
export class StaffService {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  readonly profile = signal<Instructor | null>(null);
  readonly headOf = signal<Department[]>([]);
  readonly unread = signal<AppNotification[]>([]);

  readonly isTeachingAssistant = computed(() => this.profile()?.rank === 'TeachingAssistant');
  readonly isHead = computed(() => this.headOf().length > 0);
  readonly unreadCount = computed(() => this.unread().length);

  load(): void {
    const id = this.auth.instructorId();
    this.api.instructor(id).subscribe({ next: (p) => this.profile.set(p), error: () => undefined });
    this.api.departments().subscribe({
      next: (list) => this.headOf.set(list.filter((d) => d.headInstructorId === id)),
      error: () => undefined,
    });
    this.loadUnread();
  }

  loadUnread(): void {
    this.api.notifications(true).subscribe({ next: (n) => this.unread.set(n), error: () => undefined });
  }

  markRead(id: number): void {
    this.unread.update((list) => list.filter((n) => n.id !== id));
  }
}
