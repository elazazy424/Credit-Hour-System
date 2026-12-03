import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { Section } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { SemesterService } from '../../core/semester.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { gradeStatusClass } from '../../shared/labels';
import { meetingSummary } from '../../shared/time';

/** The sections the instructor teaches (a lecture, lab or tutorial of theirs) in the chosen semester. */
@Component({
  selector: 'app-sections-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'nav.sections' | t }}</h1>
    @if (loading()) { <mat-progress-bar mode="indeterminate" /> }

    <div class="grid">
      @for (s of sections(); track s.id) {
        <a class="card section" [routerLink]="['/sections', s.id]">
          <div class="card-head">
            <strong dir="auto"><span class="ltr">{{ s.courseCode }}</span> · {{ s.courseTitle }}</strong>
            <span [class]="gradeStatusClass(s.gradeStatus)">{{ 'gradeStatus.' + s.gradeStatus | t }}</span>
          </div>
          <span class="muted">{{ 'common.section' | t }} <span class="ltr">{{ s.code }}</span> ·
            {{ 'sections.students' | t: { count: s.enrolledCount, capacity: s.capacity } }}</span>
          @for (line of meetings(s); track $index) { <span class="meeting">{{ line }}</span> }
        </a>
      } @empty {
        @if (!loading()) { <p class="muted">{{ 'sections.empty' | t }}</p> }
      }
    </div>
  `,
  styles: `
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); gap: 12px; }
    .section { display: flex; flex-direction: column; gap: 4px; margin: 0; color: inherit; text-decoration: none; }
    .section:hover { border-color: var(--mat-sys-primary); }
    .meeting { font: var(--mat-sys-body-small); }
  `,
})
export class SectionsPage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly notify = inject(NotifyService);
  private readonly semesters = inject(SemesterService);
  private readonly i18n = inject(I18nService);
  protected readonly gradeStatusClass = gradeStatusClass;

  protected readonly loading = signal(true);
  protected readonly sections = signal<Section[]>([]);

  constructor() {
    effect((onCleanup) => {
      const semesterId = this.semesters.selectedId();
      if (semesterId === null) return;
      this.loading.set(true);
      const sub = this.api.sections(semesterId, this.auth.instructorId()).subscribe({
        next: (list) => {
          this.sections.set([...list].sort((a, b) => a.courseCode.localeCompare(b.courseCode) || a.code.localeCompare(b.code)));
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

  protected meetings(s: Section): string[] {
    return meetingSummary(s.meetings, this.i18n);
  }
}
