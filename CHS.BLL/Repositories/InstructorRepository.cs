using CHS.BLL.Common;
using CHS.BLL.InstructorDtos;
using CHS.BLL.Policies;
using CHS.BLL.Interfaces;
using CHS.DAL;
using CHS.DAL.Entites;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace CHS.BLL.Repositories
{
    public class InstructorRepository : IInstructorRepository
    {
        private readonly CreditHoursSystemContext context;

        public InstructorRepository(CreditHoursSystemContext context)
        {
            this.context = context;
        }
        #region Choices of Instructor
        public async Task<IEnumerable<Semester>> GetSemesters()
        {
            //get all semesters
            return await context.Set<Semester>().ToListAsync();
        }

        public async Task<IEnumerable<Course>> GetInstructorCourses(int InsId)
        {
            //get the distinct courses of the instructor

            var query = (from Course in context.Courses
                        join courseGroup in context.CourseGroups on Course.CourseCode equals courseGroup.CourseCode
                         join lecture in context.Lectures on  courseGroup.Id equals lecture.CourseGroupId
                        where lecture.InstructorId == InsId
                        select new Course
                        {
                            CourseCode = Course.CourseCode,
                            CourseTitle = Course.CourseTitle,
                        }).Distinct();
            return await query.ToListAsync();
        }


        public async Task<List<string>> GetGroups()
        {
            // Get distinct groups
            var uniqueGroups = await context.Set<CourseGroup>().Select(group => group.Group).Distinct().ToListAsync();
            return uniqueGroups;
        }
        #endregion
        #region  Instructor TimeTable
        public async Task<List<TimeTableDto>> GetInstructorTimeTable(int Insid)
        {
            var timeTable = await context.Lectures
                .Where(t => t.InstructorId == Insid)
                .Join(
                    context.CourseGroups,
                    t => t.CourseGroupId,
                    cg => cg.Id,
                    (t, cg) => new { t, cg }
                )
                .Join(
                    context.Courses,
                    j => j.cg.CourseCode,
                    c => c.CourseCode,
                    (j, c) => new { j.t, j.cg, c }
                )
                .Join(
                    context.Lectures,
                    j => j.cg.Id,
                    l => l.CourseGroupId,
                    (j, l) => new { j.t, j.cg, j.c, l }
                )
                .Join(
                    context.ClassRooms,
                    j => j.l.ClassRoomId,
                    cr => cr.Id,
                    (j, cr) => new { j.t, j.cg, j.c, j.l, cr }
                )
                .Join(
                    context.Intervals,
                    j => j.l.IntervalIdFk,
                    i => i.Id,
                    (j, i) => new { j.t, j.cg, j.c, j.l, j.cr, i }
                )
                .Join(
                    context.Instructors,
                    j => j.l.InstructorId,
                    ins => ins.Id,
                    (j, ins) => new TimeTableDto
                    {
                        Type = j.l.Type,
                        CourseTitle = j.c.CourseTitle,
                        Group = j.cg.Group,
                        RoomName = j.cr.RoomName,
                        Day = j.l.Day,
                        StartInterval = j.i.StartInterval,
                        EndInterval = j.i.EndInterval,
                        InsName = ins.InstructorName // Add the instructor name to the TimeTableDto
                    }
                )
                .ToListAsync();
            return timeTable;
        }
        #endregion
        #region Get grades
        public async Task<IEnumerable<EvaluateDto>> Grades(string courseCode, string semesterTitle, string group)
        {
            var grades = await context.Evaluates
                .Where(e => e.CourseGroup.CourseCode == courseCode &&
                            e.CourseGroup.SemesterTitle == semesterTitle &&
                            e.CourseGroup.Group == group)
                .Select(e => new EvaluateDto
                {
                    StudentId = e.StudentId,
                    Name = e.Student.Name,
                    MidtermGrade = e.MidtermGrade,
                    PreFinalGrade = e.PreFinalGrade,
                    FinalGrade = e.FinalGrade,
                    AbsencePercent = e.AbsencePercent,
                    TotalGrade = e.TotalGrade,
                    WeekTwelve = e.WeekTwelve,
                    LetterGrade = e.LetterGrade,
                    PointsGrade = e.PointsGrade
                })
                .ToListAsync();
            return grades;
        }
        #endregion
        #region Add grades
        public async Task<OperationResult> PostGrades(IEnumerable<EvaluatePostDto> evaluatePostDtos, string courseCode, string semesterTitle, string group)
        {
            var courseGroupId = await FindCourseGroupId(courseCode, semesterTitle, group);
            if (courseGroupId == 0)
                return OperationResult.NotFound("Course group not found.");

            var dtos = evaluatePostDtos.ToList();
            if (dtos.Count == 0)
                return OperationResult.Invalid("No grades were sent.");
            if (dtos.Select(d => d.StudentId).Distinct().Count() != dtos.Count)
                return OperationResult.Invalid("Each student may appear only once.");

            var studentIds = dtos.Select(d => d.StudentId).ToList();
            var evaluations = await context.Evaluates
                .Where(e => e.CourseGroupId == courseGroupId && studentIds.Contains(e.StudentId))
                .ToListAsync();

            // Validate everything before changing anything.
            var missing = studentIds.Except(evaluations.Select(e => e.StudentId)).ToList();
            if (missing.Count > 0)
                return OperationResult.NotFound($"Students not enrolled in this course group: {string.Join(", ", missing)}.");

            var withdrawn = evaluations.Where(e => e.LetterGrade == "W").Select(e => e.StudentId).ToList();
            if (withdrawn.Count > 0)
                return OperationResult.Invalid($"Students have withdrawn from this course: {string.Join(", ", withdrawn)}.");

            foreach (var dto in dtos)
            {
                var evaluate = evaluations.First(e => e.StudentId == dto.StudentId);

                evaluate.MidtermGrade = dto.MidtermGrade;
                evaluate.WeekTwelve = dto.WeekTwelve;
                evaluate.AbsencePercent = dto.AbsencePercent;
                evaluate.PreFinalGrade = dto.PreFinalGrade;
                evaluate.FinalGrade = dto.FinalGrade;
                evaluate.TotalGrade = dto.MidtermGrade + dto.WeekTwelve + dto.PreFinalGrade + dto.FinalGrade;

                var (letter, points) = GradingPolicy.Calculate(evaluate.TotalGrade, evaluate.FinalGrade);
                evaluate.LetterGrade = letter;
                evaluate.PointsGrade = points;
            }

            await context.SaveChangesAsync();
            return OperationResult.Ok("Grades Added successfully");
        }
        #endregion
        #region get absences
        public async Task<IEnumerable<AbsenceDto>> GetAbsences(string courseCode, string semesterTitle, string group)
        {
            var courseGroupId = await FindCourseGroupId(courseCode, semesterTitle, group);

            var records = await context.Records
                .Where(r => r.CourseGroupId == courseGroupId)
                .Select(r => new { r.StudentId, r.Student!.Name, r.Week })
                .ToListAsync();

            return records
                .GroupBy(r => new { r.StudentId, r.Name })
                .Select(g => new AbsenceDto
                {
                    StudentId = g.Key.StudentId,
                    Name = g.Key.Name,
                    Weeks = g.Select(r => r.Week).OrderBy(w => w).ToList()
                })
                .ToList();
        }
        #endregion
        #region Post Absences
        public async Task<OperationResult> PostAbsences(IEnumerable<AbsencePostDto> absencePostDtos, string courseCode, string semesterTitle, string group)
        {
            var courseGroupId = await FindCourseGroupId(courseCode, semesterTitle, group);
            if (courseGroupId == 0)
                return OperationResult.NotFound("Course group not found.");

            var dtos = absencePostDtos.ToList();
            var studentIds = dtos.Select(d => d.StudentId).Distinct().ToList();
            var enrolledIds = await context.Enrolls
                .Where(e => e.CourseGroupId == courseGroupId && studentIds.Contains(e.StudentId))
                .Select(e => e.StudentId)
                .ToListAsync();

            var missing = studentIds.Except(enrolledIds).ToList();
            if (missing.Count > 0)
                return OperationResult.NotFound($"Students not enrolled in this course group: {string.Join(", ", missing)}.");

            var existing = await context.Records
                .Where(r => r.CourseGroupId == courseGroupId && studentIds.Contains(r.StudentId))
                .Select(r => new { r.StudentId, r.Week })
                .ToListAsync();
            var existingKeys = existing.Select(r => (r.StudentId, r.Week)).ToHashSet();

            foreach (var dto in dtos)
            {
                foreach (var week in dto.Week.Distinct())
                {
                    if (existingKeys.Add((dto.StudentId, week)))
                    {
                        context.Records.Add(new Record
                        {
                            StudentId = dto.StudentId,
                            CourseGroupId = courseGroupId,
                            Week = week
                        });
                    }
                }
            }

            await context.SaveChangesAsync();
            return OperationResult.Ok("Absences Added successfully");
        }
        #endregion
        #region Ownership
        public Task<bool> TeachesCourseGroup(int instructorId, string courseCode, string semesterTitle, string group)
        {
            return context.Lectures.AnyAsync(l =>
                l.InstructorId == instructorId &&
                l.CourseGroup!.CourseCode == courseCode &&
                l.CourseGroup.SemesterTitle == semesterTitle &&
                l.CourseGroup.Group == group);
        }

        private Task<int> FindCourseGroupId(string courseCode, string semesterTitle, string group)
        {
            return context.CourseGroups
                .Where(cg => cg.CourseCode == courseCode && cg.SemesterTitle == semesterTitle && cg.Group == group)
                .Select(cg => cg.Id)
                .FirstOrDefaultAsync();
        }
        #endregion
        #region Class List
        public async Task<IEnumerable<Student>> GetStudentsInCourseGroup(string courseCode, string semesterTitle, string group)
        {
            var courseGroupId = await FindCourseGroupId(courseCode, semesterTitle, group);
            return await (
                from student in context.Students
                join enroll in context.Enrolls on student.Id equals enroll.StudentId
                where enroll.CourseGroupId == courseGroupId
                select new Student
                {
                    Id = student.Id,
                    Name = student.Name,
                    Email = student.Email
                }
            ).ToListAsync();
        }
        #endregion
    }
}
