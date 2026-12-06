import { Enrollment, Semester } from '../../core/models';
import { regularSemesters, semestersWithCourses } from './student-decisions';

const semester = (id: number, term: Semester['term']): Semester =>
  ({ id, name: `S${id}`, term, year: 2026, startDate: '', endDate: '', registrationStart: '', registrationEnd: '', addDropDeadline: '', withdrawDeadline: '' });
const enrollment = (semesterId: number, status: Enrollment['status']): Enrollment =>
  ({ id: semesterId * 10, semesterId, status } as Enrollment);

describe('board decision helpers', () => {
  const semesters = [semester(1, 'Fall'), semester(2, 'Spring'), semester(3, 'Summer')];

  it('suspensions and the final chance use regular semesters only', () => {
    expect(regularSemesters(semesters).map((s) => s.id)).toEqual([1, 2]);
  });

  it('semester withdrawal offers semesters with registered or pending courses', () => {
    const enrollments = [enrollment(1, 'Completed'), enrollment(2, 'Registered'), enrollment(3, 'PendingApproval')];
    expect(semestersWithCourses(enrollments, semesters).map((s) => s.id)).toEqual([2, 3]);
  });
});
