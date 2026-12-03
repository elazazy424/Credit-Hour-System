import { ChangeDetectionStrategy, Component, effect, inject, input, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { ApiService } from '../../core/api.service';
import { AuditEntry } from '../../core/models';
import { I18nService, TranslatePipe } from '../../i18n/i18n.service';
import { ListState } from '../../shared/list-state';

interface AuditFilter {
  entity: string;
  key: string;
  page: number;
  pageSize: number;
}

export interface FieldChange {
  field: string;
  old?: string;
  new?: string;
}

/** Entities the API records changes for. */
export const AUDITED_ENTITIES = [
  'Student', 'Enrollment', 'Section', 'SectionMeeting', 'Course', 'CourseRequisite', 'AcademicProgram', 'StudyPlanCourse',
  'Department', 'Faculty', 'Instructor', 'Semester', 'Room', 'Hold', 'WaitlistEntry', 'AttendanceRecord', 'StudentSemesterRecord',
];

/** Reads the audit entry's JSON: { "Field": { "Old": x, "New": y } }. */
export function parseChanges(changes: string): FieldChange[] {
  try {
    const parsed = JSON.parse(changes) as Record<string, { Old?: unknown; New?: unknown }>;
    return Object.entries(parsed).map(([field, value]) => ({
      field,
      old: 'Old' in value ? show(value.Old) : undefined,
      new: 'New' in value ? show(value.New) : undefined,
    }));
  } catch {
    return [{ field: '—', new: changes }];
  }
}

function show(value: unknown): string {
  if (value === null || value === undefined) return '∅';
  return typeof value === 'object' ? JSON.stringify(value) : String(value);
}

@Component({
  selector: 'app-audit-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTableModule, TranslatePipe],
  templateUrl: './audit-page.html',
  styles: `
    .changes { font: var(--mat-sys-body-small); padding: 4px 0; }
    .changes div { display: flex; gap: 6px; align-items: baseline; }
    .value { overflow-wrap: anywhere; }
    .field { color: var(--mat-sys-on-surface-variant); min-width: 120px; }
    .old { text-decoration: line-through; color: var(--mat-sys-error); }
    .new { color: #17602a; }
    .reason { font-style: italic; color: var(--mat-sys-on-surface-variant); }
    .more { font: var(--mat-sys-label-small); color: var(--mat-sys-primary); }
    td.when { white-space: nowrap; }
  `,
})
export class AuditPage {
  private readonly api = inject(ApiService);
  protected readonly i18n = inject(I18nService);

  /** ?entity=Enrollment&key=12 narrows the log (linked from other pages). */
  readonly entity = input<string>();
  readonly key = input<string>();

  protected readonly entities = AUDITED_ENTITIES;
  protected readonly columns = ['when', 'user', 'record', 'action', 'changes'];
  protected readonly filter = signal<AuditFilter>({ entity: '', key: '', page: 1, pageSize: 20 });
  protected readonly list = new ListState(this.filter, (f) => this.api.audit(f));
  protected readonly expanded = signal<number | null>(null);
  protected readonly preview = 3;

  constructor() {
    effect(() => {
      const entity = this.entity() ?? '';
      const key = this.key() ?? '';
      untracked(() => this.filter.update((f) => ({ ...f, entity, key, page: 1 })));
    });
  }

  protected setFilter(change: Partial<AuditFilter>): void {
    this.filter.update((f) => ({ ...f, page: 1, ...change }));
  }

  protected onPage(event: PageEvent): void {
    this.filter.update((f) => ({ ...f, page: event.pageIndex + 1, pageSize: event.pageSize }));
  }

  protected changes(entry: AuditEntry): FieldChange[] {
    return parseChanges(entry.changes);
  }

  protected when(entry: AuditEntry): string {
    return new Intl.DateTimeFormat(this.i18n.locale(), { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(entry.timestamp));
  }

  protected toggle(id: number): void {
    this.expanded.update((current) => (current === id ? null : id));
  }
}
