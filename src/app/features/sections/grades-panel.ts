import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { filter } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { GradeEntry, GradeInput, GradeLimits, GradeSheet } from '../../core/models';
import { NotifyService } from '../../core/notify.service';
import { StaffService } from '../../core/staff.service';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { confirmAction } from '../../shared/confirm-dialog';
import { gradeStatusClass, isEditable } from '../../shared/labels';
import { runRequest } from '../../shared/run';

export type Part = 'midterm' | 'coursework' | 'practicalExam' | 'final';
export interface PartLimit { key: Part; max: number }

/**
 * The parts of a course's sheet and their maximum marks, from the limits the API sends (it checks the same).
 * Theory courses: midterm 20, coursework 20, final 60. Practical courses: coursework 10 plus a 10-mark practical exam.
 */
export function partsOf(limits: GradeLimits): PartLimit[] {
  const parts: PartLimit[] = [
    { key: 'midterm', max: limits.midterm },
    { key: 'coursework', max: limits.coursework },
  ];
  if (limits.practicalExam !== null) parts.push({ key: 'practicalExam', max: limits.practicalExam });
  parts.push({ key: 'final', max: limits.final });
  return parts;
}

/** "Midterm 20 · Coursework 20 · Final 60", in the current language. */
export function limitsText(parts: PartLimit[], t: (key: string) => string): string {
  return parts.map((p) => `${t('grades.' + p.key)} ${p.max}`).join(' · ');
}

/** Parses a typed mark: empty means not entered; anything outside 0..max is invalid. */
export function parseMark(text: string, max: number): number | null | 'invalid' {
  const trimmed = text.trim();
  if (trimmed === '') return null;
  const value = Number(trimmed);
  return Number.isFinite(value) && value >= 0 && value <= max ? value : 'invalid';
}

/**
 * The grade sheet. Anyone teaching the section enters and saves draft marks; a lecturer (not a teaching
 * assistant) then submits the sheet to the department head. After submitting the marks are read-only.
 */
@Component({
  selector: 'app-grades-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatIconModule, MatProgressBarModule, TranslatePipe],
  template: `
    @if (busy()) { <mat-progress-bar mode="indeterminate" /> }
    @if (sheet(); as sh) {
      <section class="card">
        <div class="card-head">
          <span [class]="gradeStatusClass(sh.status)">{{ 'gradeStatus.' + sh.status | t }}</span>
          <span class="muted limits">{{ limits() }}</span>
        </div>
        @if (sh.isPassFail) {
          <p class="note"><mat-icon inline>rule</mat-icon> {{ 'grades.passFailNote' | t }}</p>
        }
        @if (editable()) {
          @if (staff.isTeachingAssistant()) {
            <p class="note"><mat-icon inline>info</mat-icon> {{ 'grades.taNote' | t }}</p>
          }
        } @else {
          <p class="note"><mat-icon inline>lock</mat-icon> {{ 'grades.locked' | t }}</p>
        }

        <div class="sheet" role="table" [style.--cols]="parts().length + 1" [style.--parts]="parts().length">
          <div class="row head" role="row">
            <span role="columnheader">{{ 'grades.student' | t }}</span>
            @for (p of parts(); track p.key) { <span class="num" role="columnheader">{{ 'grades.' + p.key | t }}<small class="ltr">/{{ p.max }}</small></span> }
            <span class="num" role="columnheader">{{ 'grades.total' | t }}</span>
          </div>
          @for (e of sh.entries; track e.enrollmentId) {
            <div class="row" role="row">
              <span class="who" role="cell">
                <strong>{{ e.studentName }}</strong>
                <span class="muted ltr">{{ e.studentNumber }}</span>
                @if (e.absenceExcused) { <span class="chip warn">{{ 'grades.excused' | t }}</span> }
                @else if (e.examBarred) { <span class="chip bad">{{ 'attendance.barred' | t }}</span> }
                @if (e.gradeCap) { <span class="chip">{{ 'grades.cap' | t: { cap: e.gradeCap } }}</span> }
                @if (e.missedFinalExcused) { <span class="chip warn">{{ 'grades.incomplete' | t }}</span> }
              </span>
              @for (p of parts(); track p.key) {
                <span class="num" role="cell">
                  @if (p.key === 'final' && e.missedFinalExcused) {
                    <span class="ltr muted" [title]="'grades.makeupNote' | t">I</span>
                  } @else if (editable()) {
                    <input class="mark ltr" inputmode="decimal" [value]="text(e, p.key)" [class.invalid]="invalid(e, p.key)"
                           (input)="edit(e, p.key, $any($event.target).value)" [attr.aria-label]="e.studentName + ' · ' + ('grades.' + p.key | t)" />
                  } @else {
                    <span class="ltr">{{ e[p.key] ?? '—' }}</span>
                  }
                </span>
              }
              <span class="num total" role="cell">
                <strong class="ltr">{{ total(e) ?? '—' }}</strong>
                @if (e.letter && !changed(e)) { <span class="chip ltr">{{ e.letter }}</span> }
              </span>
            </div>
          } @empty {
            <p class="muted">{{ 'section.noStudents' | t }}</p>
          }
        </div>

        @if (editable() && sh.entries.length) {
          <div class="card-actions">
            <button mat-stroked-button (click)="save()" [disabled]="busy() || !dirty() || hasInvalid()">{{ 'grades.saveDraft' | t }}</button>
            @if (!staff.isTeachingAssistant()) {
              <button mat-flat-button (click)="submit()" [disabled]="busy() || dirty() || sh.status !== 'Draft'">{{ 'grades.submit' | t }}</button>
            }
          </div>
          @if (hasInvalid()) { <p class="error">{{ 'grades.invalid' | t }}</p> }
        }
      </section>
    }
  `,
  styles: `
    .limits { font: var(--mat-sys-body-small); }
    .note { display: flex; align-items: center; gap: 6px; font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
    /* Phones: the student's name on its own line, then the marks and the total. Wider: one line per student. */
    .row { display: grid; grid-template-columns: repeat(var(--cols), minmax(0, 1fr)); gap: 6px 4px; align-items: center;
           padding: 8px 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .row > :first-child { grid-column: 1 / -1; }
    .row.head > :first-child { display: none; }
    @media (min-width: 600px) {
      .row { grid-template-columns: minmax(150px, 1fr) repeat(var(--parts), 64px) 72px; }
      .row > :first-child { grid-column: auto; }
      .row.head > :first-child { display: block; }
    }
    .row.head { border-top: 0; font: var(--mat-sys-label-small); color: var(--mat-sys-on-surface-variant); }
    .row.head small { display: block; }
    .who { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .who .muted { font: var(--mat-sys-body-small); }
    .num { text-align: center; }
    .total { display: flex; flex-direction: column; align-items: center; gap: 2px; }
    .mark { width: 52px; box-sizing: border-box; padding: 6px 4px; text-align: center; font: var(--mat-sys-body-large);
            border: 1px solid var(--mat-sys-outline); border-radius: 8px; background: var(--mat-sys-surface); color: inherit; }
    .mark:focus { outline: 2px solid var(--mat-sys-primary); border-color: transparent; }
    .mark.invalid { border-color: var(--mat-sys-error); background: var(--mat-sys-error-container); }
    .error { color: var(--mat-sys-error); font: var(--mat-sys-body-small); text-align: end; }
  `,
})
export class GradesPanel {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly dialog = inject(MatDialog);
  private readonly i18n = inject(I18nService);
  protected readonly staff = inject(StaffService);
  protected readonly gradeStatusClass = gradeStatusClass;

  readonly sectionId = input.required<number>();
  /** Emitted after the sheet's status changes, so the page can refresh the section. */
  readonly changed$ = output<void>({ alias: 'changed' });

  protected readonly busy = signal(false);
  protected readonly sheet = signal<GradeSheet | null>(null);
  /** Typed text by enrollment and part, for marks changed since the last save. */
  private readonly edits = signal(new Map<string, string>());

  protected readonly parts = computed(() => {
    const sheet = this.sheet();
    return sheet ? partsOf(sheet.limits) : [];
  });
  protected readonly limits = computed(() => limitsText(this.parts(), (key) => this.i18n.t(key)));
  protected readonly editable = computed(() => isEditable(this.sheet()?.status ?? 'Approved'));
  protected readonly dirty = computed(() => this.edits().size > 0);
  protected readonly hasInvalid = computed(() =>
    [...this.edits()].some(([key, text]) => parseMark(text, this.maxOf(key.split(':')[1] as Part)) === 'invalid'),
  );

  constructor() {
    effect(() => {
      const id = this.sectionId();
      runRequest(this.busy, this.notify, this.api.grades(id), (sheet) => this.show(sheet));
    });
  }

  protected text(e: GradeEntry, part: Part): string {
    return this.edits().get(`${e.enrollmentId}:${part}`) ?? (e[part] === null ? '' : String(e[part]));
  }

  protected invalid(e: GradeEntry, part: Part): boolean {
    const typed = this.edits().get(`${e.enrollmentId}:${part}`);
    return typed !== undefined && parseMark(typed, this.maxOf(part)) === 'invalid';
  }

  private maxOf(part: Part): number {
    return this.parts().find((p) => p.key === part)?.max ?? 0;
  }

  protected changed(e: GradeEntry): boolean {
    return this.parts().some((p) => this.edits().has(`${e.enrollmentId}:${p.key}`));
  }

  protected edit(e: GradeEntry, part: Part, value: string): void {
    const next = new Map(this.edits());
    const saved = e[part] === null ? '' : String(e[part]);
    if (value.trim() === saved) next.delete(`${e.enrollmentId}:${part}`);
    else next.set(`${e.enrollmentId}:${part}`, value);
    this.edits.set(next);
  }

  /** The sum of the parts as typed; blank while nothing is entered. */
  protected total(e: GradeEntry): number | null {
    const values = this.parts().map((p) => parseMark(this.text(e, p.key), p.max));
    if (values.every((v) => v === null)) return null;
    return values.reduce<number>((sum, v) => sum + (typeof v === 'number' ? v : 0), 0);
  }

  protected save(): void {
    const sheet = this.sheet();
    if (!sheet || this.hasInvalid()) return;
    const grades: GradeInput[] = sheet.entries.filter((e) => this.changed(e)).map((e) => {
      const mark = (part: Part) => parseMark(this.text(e, part), this.maxOf(part)) as number | null;
      return {
        enrollmentId: e.enrollmentId,
        midterm: mark('midterm'),
        coursework: mark('coursework'),
        practicalExam: sheet.hasPracticalExam ? mark('practicalExam') : null,
        final: mark('final'),
      };
    });
    runRequest(this.busy, this.notify, this.api.saveGrades(sheet.sectionId, grades), (saved) => {
      this.show(saved);
      this.notify.success(this.i18n.t('grades.saved', { code: saved.courseCode }));
      this.changed$.emit();
    });
  }

  protected submit(): void {
    const sheet = this.sheet();
    if (!sheet) return;
    const parts = partsOf(sheet.limits);
    const missing = sheet.entries.filter(
      (e) => !e.examBarred && parts.some((p) => e[p.key] === null && !(p.key === 'final' && e.missedFinalExcused)),
    ).length;
    confirmAction(this.dialog, {
      title: this.i18n.t('grades.submitTitle', { code: sheet.courseCode }),
      message: this.i18n.t('grades.submitMessage') + (missing ? ' ' + this.i18n.t('grades.missing', { count: missing }) : ''),
      confirm: this.i18n.t('grades.submit'),
    })
      .pipe(filter(Boolean))
      .subscribe(() =>
        runRequest(this.busy, this.notify, this.api.submitGrades(sheet.sectionId), (submitted) => {
          this.show(submitted);
          this.notify.success(this.i18n.t('grades.submitted'));
          this.changed$.emit();
        }),
      );
  }

  private show(sheet: GradeSheet): void {
    this.sheet.set({ ...sheet, entries: [...sheet.entries].sort((a, b) => a.studentName.localeCompare(b.studentName)) });
    this.edits.set(new Map());
  }
}
