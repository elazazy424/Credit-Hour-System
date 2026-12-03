import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { Section } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { StaffService } from '../../core/staff.service';
import { TranslatePipe } from '../../i18n/i18n.service';
import { gradeStatusClass } from '../../shared/labels';
import { departmentSections } from './department-sections';

/** For department heads: the grade sheets of their department's sections, submitted ones first. */
@Component({
  selector: 'app-approvals-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonToggleModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <div class="page-header">
      <h1 class="page-title">{{ 'nav.approvals' | t }}</h1>
      <span class="spacer"></span>
      <mat-button-toggle-group [value]="show()" (change)="show.set($event.value)" hideSingleSelectionIndicator>
        <mat-button-toggle value="submitted">{{ 'approvals.waiting' | t }} ({{ submittedCount() }})</mat-button-toggle>
        <mat-button-toggle value="all">{{ 'approvals.all' | t }}</mat-button-toggle>
      </mat-button-toggle-group>
    </div>
    @if (loading()) { <mat-progress-bar mode="indeterminate" /> }

    @if (!staff.isHead()) {
      <p class="muted">{{ 'approvals.notHead' | t }}</p>
    } @else {
      <p class="muted">{{ 'approvals.departments' | t: { names: departmentNames() } }}</p>
      @for (s of visible(); track s.id) {
        <a class="card row-card" [routerLink]="['/approvals', s.id]">
          <div class="grow">
            <strong dir="auto"><span class="ltr">{{ s.courseCode }}</span> · {{ s.courseTitle }}</strong>
            <span class="muted">{{ 'common.section' | t }} <span class="ltr">{{ s.code }}</span> ·
              {{ 'sections.students' | t: { count: s.enrolledCount, capacity: s.capacity } }}</span>
          </div>
          <span [class]="gradeStatusClass(s.gradeStatus)">{{ 'gradeStatus.' + s.gradeStatus | t }}</span>
          <mat-icon class="go">chevron_right</mat-icon>
        </a>
      } @empty {
        @if (!loading()) { <p class="muted">{{ 'approvals.none' | t }}</p> }
      }
    }
  `,
  styles: `
    .row-card { display: flex; align-items: center; gap: 12px; color: inherit; text-decoration: none; }
    .row-card:hover { border-color: var(--mat-sys-primary); }
    .grow { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
    .go { color: var(--mat-sys-on-surface-variant); }
    :host-context([dir='rtl']) .go { transform: scaleX(-1); }
  `,
})
export class ApprovalsPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly semesters = inject(SemesterService);
  protected readonly staff = inject(StaffService);
  protected readonly gradeStatusClass = gradeStatusClass;

  protected readonly loading = signal(false);
  protected readonly show = signal<'submitted' | 'all'>('submitted');
  private readonly sections = signal<Section[]>([]);

  protected readonly departmentNames = computed(() => this.staff.headOf().map((d) => d.name).join(', '));
  protected readonly submittedCount = computed(() => this.sections().filter((s) => s.gradeStatus === 'Submitted').length);
  protected readonly visible = computed(() =>
    this.sections()
      .filter((s) => this.show() === 'all' || s.gradeStatus === 'Submitted')
      .sort((a, b) => Number(b.gradeStatus === 'Submitted') - Number(a.gradeStatus === 'Submitted') ||
        a.courseCode.localeCompare(b.courseCode) || a.code.localeCompare(b.code)),
  );

  constructor() {
    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      const departments = this.staff.headOf();
      if (semesterId === null || departments.length === 0) return;
      this.loading.set(true);
      const sub = departmentSections(this.api, departments, semesterId).subscribe({
        next: (list) => {
          this.sections.set(list);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          this.notify.error(e);
        },
      });
      onCleanup(() => sub.unsubscribe());
    });
  }
}
