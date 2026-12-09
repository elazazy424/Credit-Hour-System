import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { Transcript } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { saveBlob } from '../../shared/download';
import { standingClass } from '../../shared/labels';
import { runRequest } from '../../shared/run';

@Component({
  selector: 'app-transcript-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    <div class="page-header">
      <h1 class="page-title">{{ 'nav.transcript' | t }}</h1>
      <span class="spacer"></span>
      <button mat-stroked-button (click)="download()" [disabled]="busy()"><mat-icon>download</mat-icon>{{ 'transcript.pdf' | t }}</button>
    </div>
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }

    @if (transcript(); as tr) {
      <div class="stats">
        <div class="stat"><span>{{ 'common.gpa' | t }}</span><strong class="ltr">{{ i18n.number(tr.cumulativeGpa) }}</strong></div>
        <div class="stat"><span>{{ 'common.earnedHours' | t }}</span><strong>{{ tr.earnedCreditHours }}</strong></div>
        <div class="stat"><span>{{ 'common.standing' | t }}</span>
          <strong><span [class]="standingClass(tr.standing)">{{ 'standing.' + tr.standing | t }}</span></strong></div>
        <div class="stat"><span>{{ 'transcript.rating' | t }}</span><strong>{{ 'rating.' + tr.rating | t }}</strong></div>
      </div>

      @for (sem of tr.semesters; track sem.semesterId) {
        <section class="card">
          <div class="card-head">
            <h2>{{ sem.semesterName }}</h2>
            <span [class]="standingClass(sem.standing)">{{ 'standing.' + sem.standing | t }}</span>
          </div>
          @if (sem.notRegistered) {
            <div class="alert bad"><mat-icon>report</mat-icon><div>{{ 'transcript.notRegistered' | t }}</div></div>
          } @else {
          <table class="mini-table">
            <thead><tr>
              <th>{{ 'common.course' | t }}</th><th class="num">{{ 'common.hours' | t }}</th><th class="num">{{ 'transcript.grade' | t }}</th>
            </tr></thead>
            <tbody>
              @for (c of sem.courses; track $index) {
                <tr [class.muted]="!c.countsInGpa">
                  <td><span class="ltr">{{ c.courseCode }}</span> {{ c.courseTitle }}
                    @if (c.isRetake) { <span class="chip">{{ 'registration.retake' | t }}</span> }</td>
                  <td class="num">{{ c.creditHours }}</td>
                  <td class="num ltr">{{ c.letter ?? '—' }}</td>
                </tr>
              }
            </tbody>
          </table>
          <p class="totals">
            {{ 'transcript.semesterGpa' | t }} <strong class="ltr">{{ i18n.number(sem.semesterGpa) }}</strong> ·
            {{ 'transcript.cumulative' | t }} <strong class="ltr">{{ i18n.number(sem.cumulativeGpa) }}</strong> ·
            {{ 'transcript.hours' | t }} <strong>{{ sem.earnedHours }}</strong> ·
            {{ 'transcript.rating' | t }} <strong>{{ 'rating.' + sem.rating | t }}</strong>
          </p>
          }
        </section>
      } @empty {
        <p class="muted">{{ 'transcript.empty' | t }}</p>
      }
      @if (tr.transferCredits.length) {
        <h2 class="section-title">{{ 'transcript.transfers' | t }}</h2>
        <section class="card">
          <table class="mini-table">
            <thead><tr>
              <th>{{ 'common.course' | t }}</th><th class="num">{{ 'common.hours' | t }}</th><th class="num">{{ 'transcript.grade' | t }}</th>
            </tr></thead>
            <tbody>
              @for (c of tr.transferCredits; track c.id) {
                <tr>
                  <td><span class="ltr">{{ c.courseCode }}</span> {{ c.courseTitle }}
                    <div class="muted small">{{ 'transcript.transferFrom' | t: { course: c.originalCourse, institution: c.institution } }}
                      @if (c.fromSemesterSystem) { · {{ 'transcript.semesterSystem' | t }} }</div></td>
                  <td class="num">{{ c.creditHours }}</td>
                  <td class="num ltr">{{ c.letter }}</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      }
      <p class="muted small">{{ 'transcript.note' | t }}</p>
    }
  `,
  styles: `
    .totals { margin: 12px 0 0; font: var(--mat-sys-body-small); }
    tr.muted td { color: var(--mat-sys-on-surface-variant); }
    .small { font: var(--mat-sys-body-small); }
  `,
})
export class TranscriptPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly studentId = inject(AuthService).studentId();
  protected readonly i18n = inject(I18nService);
  protected readonly standingClass = standingClass;

  protected readonly busy = signal(false);
  protected readonly transcript = signal<Transcript | null>(null);

  constructor() {
    runRequest(this.busy, this.notify, this.api.transcript(this.studentId), (t) => this.transcript.set(t));
  }

  protected download(): void {
    runRequest(this.busy, this.notify, this.api.transcriptPdf(this.studentId), (blob) => saveBlob(blob, 'transcript.pdf'));
  }
}
