import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTabsModule } from '@angular/material/tabs';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { Enrollment, Section } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { runRequest } from '../../shared/run';
import { meetingSummary } from '../../shared/time';
import { AttendancePanel } from './attendance-panel';
import { GradesPanel } from './grades-panel';

/** One section: who is in it, weekly attendance, and the grade sheet. */
@Component({
  selector: 'app-section-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressBarModule, MatTabsModule, TranslatePipe, AttendancePanel, GradesPanel],
  template: `
    <a mat-button routerLink="/sections" class="back"><mat-icon>arrow_back</mat-icon>{{ 'nav.sections' | t }}</a>
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

    @if (section(); as s) {
      <h1 class="page-title"><span dir="auto"><span class="ltr">{{ s.courseCode }}</span> · {{ s.courseTitle }}</span></h1>
      <p class="muted">{{ s.semesterName }} · {{ 'common.section' | t }} <span class="ltr">{{ s.code }}</span> ·
        {{ 'sections.students' | t: { count: s.enrolledCount, capacity: s.capacity } }}</p>
      @for (line of meetings(s); track $index) { <div class="meeting">{{ line }}</div> }

      <mat-tab-group mat-stretch-tabs="false" [selectedIndex]="tab()" (selectedIndexChange)="tab.set($event)" class="tabs">
        <mat-tab [label]="'section.roster' | t">
          <section class="card">
            @for (e of roster(); track e.id) {
              <div class="student">
                <span class="ltr number">{{ e.studentNumber }}</span>
                <span class="grow">{{ e.studentName }}</span>
                @if (e.isRetake) { <span class="chip">{{ 'section.retake' | t }}</span> }
                @if (e.status === 'PendingApproval') { <span class="chip warn">{{ 'section.pending' | t }}</span> }
              </div>
            } @empty {
              <p class="muted">{{ 'section.noStudents' | t }}</p>
            }
          </section>
        </mat-tab>
        <mat-tab [label]="'section.attendance' | t">
          <ng-template matTabContent><app-attendance-panel [sectionId]="s.id" [semesterId]="s.semesterId" /></ng-template>
        </mat-tab>
        <mat-tab [label]="'section.grades' | t">
          <ng-template matTabContent><app-grades-panel [sectionId]="s.id" (changed)="reloadSection()" /></ng-template>
        </mat-tab>
      </mat-tab-group>
    }
  `,
  styles: `
    .back { margin: -8px 0 8px; }
    :host-context([dir='rtl']) .back mat-icon { transform: scaleX(-1); }
    .page-title { margin-bottom: 4px; }
    .muted { margin: 0 0 4px; }
    .meeting { font: var(--mat-sys-body-small); }
    .tabs { margin-top: 12px; }
    .tabs .card { margin-top: 12px; }
    .student { display: flex; align-items: center; gap: 12px; padding: 8px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .student:first-of-type { border-top: 0; }
    .number { font: var(--mat-sys-label-large); color: var(--mat-sys-on-surface-variant); min-width: 80px; }
    .grow { flex: 1; min-width: 0; }
  `,
})
export class SectionPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly i18n = inject(I18nService);

  /** From the route (sections/:id). */
  readonly id = input.required<string>();

  protected readonly busy = signal(false);
  protected readonly section = signal<Section | null>(null);
  protected readonly roster = signal<Enrollment[]>([]);
  protected readonly tab = signal(0);

  constructor() {
    effect(() => {
      const id = Number(this.id());
      this.reloadSection();
      runRequest(signal(false), this.notify, this.api.roster(id), (list) =>
        this.roster.set(list.filter((e) => e.status === 'Registered' || e.status === 'PendingApproval' || e.status === 'Completed')
          .sort((a, b) => a.studentName.localeCompare(b.studentName))),
      );
    });
  }

  protected reloadSection(): void {
    runRequest(this.busy, this.notify, this.api.section(Number(this.id())), (s) => this.section.set(s));
  }

  protected meetings(s: Section): string[] {
    return meetingSummary(s.meetings, this.i18n);
  }
}
