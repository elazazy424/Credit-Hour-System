import { AcademicStanding, AuditStatus, EnrollmentStatus } from '../core/models';

/** Chip colour for an academic standing. */
export function standingClass(standing: AcademicStanding): string {
  return standing === 'Good' || standing === 'DeansList' ? 'chip good' : standing === 'Probation' ? 'chip warn' : 'chip bad';
}

export function enrollmentClass(status: EnrollmentStatus): string {
  switch (status) {
    case 'Registered':
    case 'Completed':
      return 'chip good';
    case 'PendingApproval':
      return 'chip warn';
    case 'Rejected':
      return 'chip bad';
    default:
      return 'chip';
  }
}

export function auditClass(status: AuditStatus): string {
  return status === 'Passed' || status === 'Transferred' ? 'chip good' : status === 'PendingPrerequisite' ? 'chip warn' : status === 'InProgress' ? 'chip info' : status === 'Failed' ? 'chip bad' : 'chip';
}
