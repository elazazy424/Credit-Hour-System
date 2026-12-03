import { AcademicStanding, GradeStatus } from '../core/models';

/** Chip colour for a grade sheet's place in the workflow. */
export function gradeStatusClass(status: GradeStatus): string {
  switch (status) {
    case 'NotEntered':
      return 'chip';
    case 'Draft':
      return 'chip warn';
    case 'Submitted':
      return 'chip info';
    default:
      return 'chip good';
  }
}

export function standingClass(standing: AcademicStanding): string {
  return standing === 'Good' || standing === 'DeansList' ? 'chip good' : standing === 'Probation' ? 'chip warn' : 'chip bad';
}

/** Marks can be changed until the sheet is submitted. */
export function isEditable(status: GradeStatus): boolean {
  return status === 'NotEntered' || status === 'Draft';
}
