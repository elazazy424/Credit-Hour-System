import { Observable, forkJoin, map, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Department, Section } from '../../core/models';

/** Sections of a semester whose course belongs to one of the given departments (the ones this instructor heads). */
export function departmentSections(api: ApiService, departments: Department[], semesterId: number): Observable<Section[]> {
  if (departments.length === 0) return of([]);
  return forkJoin({
    courses: forkJoin(departments.map((d) => api.departmentCourses(d.id))),
    sections: api.sections(semesterId),
  }).pipe(
    map(({ courses, sections }) => {
      const ids = new Set(courses.flat().map((c) => c.id));
      return sections.filter((s) => ids.has(s.courseId));
    }),
  );
}
