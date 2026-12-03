import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, map, of, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Instructor, ROLES, Role, Student, UserInfo } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { ListState } from '../../shared/list-state';
import { runRequest } from '../../shared/run';

interface UserFilter {
  search: string;
  page: number;
  pageSize: number;
}

@Component({
  selector: 'app-users-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, MatAutocompleteModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatSidenavModule, MatTableModule, TranslatePipe,
  ],
  templateUrl: './users-page.html',
})
export class UsersPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);

  protected readonly roles = ROLES;
  protected readonly columns = ['userName', 'displayName', 'email', 'roles', 'linked'];
  protected readonly filter = signal<UserFilter>({ search: '', page: 1, pageSize: 20 });
  protected readonly list = new ListState(this.filter, (f) => this.api.users(f));
  protected readonly instructors = signal<Instructor[]>([]);

  /** null = closed, 'new' = create form, otherwise the user being edited. */
  protected readonly panel = signal<UserInfo | 'new' | null>(null);
  protected readonly editing = computed(() => {
    const p = this.panel();
    return p && p !== 'new' ? p : null;
  });
  protected readonly saving = signal(false);

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly createForm = this.fb.group({
    userName: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(256)]],
    displayName: ['', [Validators.required, Validators.maxLength(200)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(100)]],
  });
  protected readonly roleForm = this.fb.group({
    role: ['Registrar' as Role, Validators.required],
    studentId: [null as number | null],
    instructorId: [null as number | null],
  });
  protected readonly role = toSignal(this.roleForm.controls.role.valueChanges, { initialValue: this.roleForm.controls.role.value });

  // Student lookup for the Student role
  protected readonly studentSearch = new FormControl<string | Student>('', { nonNullable: true });
  protected readonly studentMatches = toSignal(
    this.studentSearch.valueChanges.pipe(
      debounceTime(250),
      switchMap((text) =>
        typeof text === 'string' && text.trim().length >= 2
          ? this.api.students({ search: text.trim(), page: 1, pageSize: 10 }).pipe(map((r) => r.items), catchError(() => of([])))
          : of([] as Student[]),
      ),
    ),
    { initialValue: [] as Student[] },
  );
  protected readonly studentLabel = (s: Student | string | null) => (s && typeof s !== 'string' ? `${s.studentNumber} — ${s.fullName}` : (s ?? ''));

  ngOnInit(): void {
    this.api.allInstructors().subscribe({ next: (i) => this.instructors.set(i), error: () => undefined });
  }

  protected instructorName(id: number): string {
    return this.instructors().find((i) => i.id === id)?.fullName ?? `#${id}`;
  }

  protected setFilter(change: Partial<UserFilter>): void {
    this.filter.update((f) => ({ ...f, page: 1, ...change }));
  }

  protected onPage(event: PageEvent): void {
    this.filter.update((f) => ({ ...f, page: event.pageIndex + 1, pageSize: event.pageSize }));
  }

  protected openNew(): void {
    this.createForm.reset();
    this.panel.set('new');
  }

  protected open(user: UserInfo): void {
    this.roleForm.reset({ role: 'Registrar', studentId: null, instructorId: null });
    this.studentSearch.reset('');
    this.panel.set(user);
  }

  protected close(): void {
    this.panel.set(null);
  }

  protected create(): void {
    if (this.createForm.invalid) {
      this.createForm.markAllAsTouched();
      return;
    }
    const value = this.createForm.getRawValue();
    const request = { ...value, userName: value.userName.trim(), displayName: value.displayName.trim(), email: value.email.trim() };
    runRequest(this.saving, this.notify, this.api.createUser(request), (user) => {
      this.notify.success(this.i18n.t('users.created', { name: user.userName }));
      this.list.reload();
      this.open(user);
    });
  }

  protected pickStudent(student: Student): void {
    this.roleForm.controls.studentId.setValue(student.id);
  }

  protected assign(): void {
    const user = this.editing();
    if (!user) return;
    const { role, studentId, instructorId } = this.roleForm.getRawValue();
    if (role === 'Student' && !studentId) return this.notify.fail(this.i18n.t('users.pickStudent'));
    if (role === 'Instructor' && !instructorId) return this.notify.fail(this.i18n.t('users.pickInstructor'));
    const request = {
      userName: user.userName,
      role,
      studentId: role === 'Student' ? studentId : null,
      instructorId: role === 'Instructor' ? instructorId : null,
    };
    runRequest(this.saving, this.notify, this.api.assignRole(request), (updated) => {
      this.notify.success(this.i18n.t('users.roleAdded', { role: this.i18n.t('roles.' + role), name: updated.userName }));
      this.panel.set(updated);
      this.list.reload();
    });
  }
}
