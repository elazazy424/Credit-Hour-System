import { Injectable, computed, inject, signal } from '@angular/core';
import { forkJoin, of, catchError } from 'rxjs';
import { ApiService } from './api.service';
import { Semester } from './models';

const STORAGE_KEY = 'chs.instructor.semester';

/** The semester chosen in the top bar. Defaults to the API's current semester. */
@Injectable({ providedIn: 'root' })
export class SemesterService {
  private readonly api = inject(ApiService);

  readonly semesters = signal<Semester[]>([]);
  readonly selectedId = signal<number | null>(readStored());
  readonly selected = computed(() => this.semesters().find((s) => s.id === this.selectedId()) ?? null);

  load(): void {
    forkJoin({
      all: this.api.semesters(),
      current: this.api.currentSemester().pipe(catchError(() => of(null))),
    }).subscribe(({ all, current }) => {
      const sorted = [...all].sort((a, b) => b.startDate.localeCompare(a.startDate));
      this.semesters.set(sorted);
      const stored = this.selectedId();
      if (stored === null || !sorted.some((s) => s.id === stored)) {
        this.select(current?.id ?? sorted[0]?.id ?? null);
      }
    });
  }

  select(id: number | null): void {
    this.selectedId.set(id);
    if (id === null) localStorage.removeItem(STORAGE_KEY);
    else localStorage.setItem(STORAGE_KEY, String(id));
  }

  /** True while the semester's registration window is open (dates compared as yyyy-MM-dd). */
  isRegistrationOpen(semester: Semester, today = new Date().toISOString().slice(0, 10)): boolean {
    return semester.registrationStart <= today && today <= semester.registrationEnd;
  }
}

function readStored(): number | null {
  const raw = localStorage.getItem(STORAGE_KEY);
  return raw ? Number(raw) : null;
}
