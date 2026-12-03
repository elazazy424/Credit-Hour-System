import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { MEETING_TYPES, MeetingType, Room, RoomRequest } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { matches, runRequest } from '../../shared/run';

@Component({
  selector: 'app-rooms-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule,
    MatSelectModule, MatSidenavModule, MatTableModule, TranslatePipe,
  ],
  templateUrl: './rooms-page.html',
})
export class RoomsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);

  protected readonly types = MEETING_TYPES;
  protected readonly columns = ['name', 'building', 'type', 'capacity', 'links'];
  protected readonly search = signal('');
  protected readonly type = signal<MeetingType | null>(null);
  protected readonly rooms = signal<Room[]>([]);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);
  protected readonly rows = computed(() =>
    this.rooms().filter((r) => (this.type() === null || r.type === this.type()) && matches(this.search(), r.name, r.building)),
  );

  protected readonly panelOpen = signal(false);
  protected readonly editing = signal<Room | null>(null);
  protected readonly saving = signal(false);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(50)]],
    building: ['', Validators.maxLength(100)],
    capacity: [40, [Validators.required, Validators.min(1), Validators.max(2000)]],
    type: ['Lecture' as MeetingType, Validators.required],
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.api.rooms().subscribe({
      next: (rooms) => {
        this.rooms.set(rooms);
        this.loading.set(false);
      },
      error: (e: unknown) => {
        this.loading.set(false);
        this.failed.set(true);
        this.notify.error(e);
      },
    });
  }

  protected open(room: Room | null): void {
    this.editing.set(room);
    this.form.reset({ name: room?.name ?? '', building: room?.building ?? '', capacity: room?.capacity ?? 40, type: room?.type ?? 'Lecture' });
    this.panelOpen.set(true);
  }

  protected close(): void {
    this.panelOpen.set(false);
    this.editing.set(null);
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const request: RoomRequest = { ...value, name: value.name.trim(), building: value.building.trim() || null };
    const existing = this.editing();
    runRequest(this.saving, this.notify, existing ? this.api.updateRoom(existing.id, request) : this.api.createRoom(request), (saved) => {
      this.notify.success(this.i18n.t('common.saved'));
      this.editing.set(saved);
      this.load();
    });
  }

  protected remove(): void {
    const room = this.editing();
    if (!room) return;
    confirmAction(this.dialog, {
      title: this.i18n.t('rooms.deleteTitle'),
      message: this.i18n.t('rooms.deleteMessage', { name: room.name }),
      confirm: this.i18n.t('common.delete'),
      danger: true,
    })
      .pipe(filter((ok) => ok === true), switchMap(() => this.api.deleteRoom(room.id)))
      .subscribe({
        next: () => {
          this.notify.success(this.i18n.t('common.deleted'));
          this.close();
          this.load();
        },
        error: (e: unknown) => this.notify.error(e),
      });
  }
}
