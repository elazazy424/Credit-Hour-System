using CHS.BLL.Common;
using CHS.BLL.Interfaces;
using CHS.BLL.Policies;
using CHS.BLL.StudentDtos;
using CHS.DAL;
using CHS.DAL.Entites;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace CHS.BLL.Repositories
{
    public class StudentRepository : IStudentRepository
    {
        private readonly CreditHoursSystemContext context;

        public StudentRepository(CreditHoursSystemContext context)
        {
            this.context = context;
        }

        #region get student TimeTable
        public async Task<List<TimeTableStudentDto>> GetStudentTimeTable(int studentId)
        {
            var timeTable = await context.Enrolls
                .Where(sc => sc.StudentId == studentId) // Filter by the student ID
                .Join(
                    context.CourseGroups,
                    sc => sc.CourseGroupId,
                    cg => cg.Id,
                    (sc, cg) => new { sc, cg }
                )
                .Join(
                    context.Courses,
                    j => j.cg.CourseCode,
                    c => c.CourseCode,
                    (j, c) => new { j.sc, j.cg, c }
                )
                .Join(
                    context.Lectures,
                    j => j.cg.Id,
                    l => l.CourseGroupId,
                    (j, l) => new { j.sc, j.cg, j.c, l }
                )
                .Join(
                    context.ClassRooms,
                    j => j.l.ClassRoomId,
                    cr => cr.Id,
                    (j, cr) => new { j.sc, j.cg, j.c, j.l, cr }
                )
                .Join(
                    context.Intervals,
                    j => j.l.IntervalIdFk,
                    i => i.Id,
                    (j, i) => new { j.sc, j.cg, j.c, j.l, j.cr, i }
                )
                .Join(
                    context.Instructors,
                    j => j.l.InstructorId,
                    ins => ins.Id,
                    (j, ins) => new TimeTableStudentDto
                    {
                        Type = j.l.Type,
                        CourseTitle = j.c.CourseTitle,
                        Group = j.cg.Group,
                        RoomName = j.cr.RoomName,
                        Day = j.l.Day,
                        StartInterval = j.i.StartInterval,
                        EndInterval = j.i.EndInterval,
                        InsName = ins.InstructorName
                    }
                )
                .ToListAsync();

            return timeTable;
        }
        #endregion

        #region get the courses that are available for the student to enroll in a semester
        public async Task<List<CourseDataDto>> GetCoursesBySemesterTitle(string semesterTitle, int studentId)
        {
            await SaveExistingTrackerInfo(studentId, semesterTitle);

            var notPassed = GradingPolicy.NotPassedLetters;

            var courseData = await (from c in context.Courses
                                    join cg in context.CourseGroups on c.CourseCode equals cg.CourseCode
                                    join l in context.Lectures on cg.Id equals l.CourseGroupId
                                    join i in context.Intervals on l.IntervalIdFk equals i.Id
                                    where cg.SemesterTitle == semesterTitle && l.Type == "Lecture" &&
                                          // Exclude courses the student already passed
                                          !context.Evaluates.Any(e => e.StudentId == studentId &&
                                                                      e.CourseGroup.CourseCode == c.CourseCode &&
                                                                      !notPassed.Contains(e.LetterGrade)) &&
                                          // Exclude courses the student is currently taking (ungraded)
                                          !context.Evaluates.Any(e => e.StudentId == studentId &&
                                                                      e.CourseGroup.CourseCode == c.CourseCode &&
                                                                      e.LetterGrade == "U") &&
                                          // Prerequisite must have been passed (previously this compared the course with itself)
                                          (c.PrerequisiteCode == null ||
                                           context.Evaluates.Any(e => e.StudentId == studentId &&
                                                                      e.CourseGroup.CourseCode == c.PrerequisiteCode &&
                                                                      !notPassed.Contains(e.LetterGrade)))
                                    select new CourseDataDto
                                    {
                                        CourseCode = c.CourseCode,
                                        CourseTitle = c.CourseTitle,
                                        CourseGroups = cg.Group,
                                        CreditHours = c.CreditHours,
                                        PrerequisiteCourseCode = c.PrerequisiteCode,
                                        LectureDay = l.Day,
                                        LectureStartTime = i.StartInterval,
                                        LectureEndTime = i.EndInterval
                                    }).ToListAsync();

            return courseData;
        }
        #endregion

        #region save tracker info: declares maximum hours for the student according to accumulative GPA
        public async Task SaveExistingTrackerInfo(int studentId, string semesterTitle)
        {
            var student = await context.Students.FirstOrDefaultAsync(s => s.Id == studentId);
            if (student == null)
                return;

            // Already have a tracker row for this semester: nothing to do.
            if (await context.studentTrackers.AnyAsync(st => st.StudentId == studentId && st.SemesterTitle == semesterTitle))
                return;

            var latestTrackerInfo = await context.studentTrackers
                .Where(st => st.StudentId == studentId)
                .OrderByDescending(st => st.Tracker)
                .FirstOrDefaultAsync();

            var newTrackerEntry = new StudentTracker
            {
                StudentId = studentId,
                SemesterTitle = semesterTitle,
                Tracker = (latestTrackerInfo?.Tracker ?? 0) + 1,
                MaximumHours = latestTrackerInfo == null && !CreditHourPolicy.IsSummer(semesterTitle)
                    ? CreditHourPolicy.FirstSemesterMaximumHours
                    : CreditHourPolicy.MaximumHours(student.AccumulativeGpa, CreditHourPolicy.IsSummer(semesterTitle))
            };

            context.studentTrackers.Add(newTrackerEntry);
            await context.SaveChangesAsync();
        }
        #endregion

        #region Enroll in a course
        public Task<OperationResult> EnrollStudentInCourseGroup(EnrollmentRequestDto request) =>
            EnrollAsync(request, allowRetakeOfPassedCourse: false);

        /// <summary>
        /// Enrolls a student after checking: the student and group exist, registration is open,
        /// the student is not already in this course this semester, the prerequisite is passed,
        /// the maximum hours are not exceeded, there is no timetable clash, and a seat is free.
        /// The seat is reserved with a single conditional UPDATE so two students cannot take the last seat.
        /// </summary>
        private async Task<OperationResult> EnrollAsync(EnrollmentRequestDto request, bool allowRetakeOfPassedCourse)
        {
            var student = await context.Students.FindAsync(request.StudentId);
            if (student == null)
                return OperationResult.NotFound("Student not found.");

            var courseGroup = await context.CourseGroups
                .Include(cg => cg.Course)
                .Include(cg => cg.Semester)
                .FirstOrDefaultAsync(cg =>
                    cg.CourseCode == request.CourseCode &&
                    cg.SemesterTitle == request.SemesterTitle &&
                    cg.Group == request.Group);

            if (courseGroup == null || courseGroup.Course == null)
                return OperationResult.NotFound("Course group not found.");

            if (IsRegistrationClosed(courseGroup.Semester))
                return OperationResult.Invalid("Registration for this semester is closed.");

            var alreadyInCourse = await context.Enrolls.AnyAsync(e =>
                e.StudentId == request.StudentId &&
                e.CourseGroup!.CourseCode == request.CourseCode &&
                e.CourseGroup.SemesterTitle == request.SemesterTitle);
            if (alreadyInCourse)
                return OperationResult.Conflict("Enrolled before.");

            var notPassed = GradingPolicy.NotPassedLetters;
            if (!allowRetakeOfPassedCourse)
            {
                var passedBefore = await context.Evaluates.AnyAsync(e =>
                    e.StudentId == request.StudentId &&
                    e.CourseGroup.CourseCode == request.CourseCode &&
                    !notPassed.Contains(e.LetterGrade));
                if (passedBefore)
                    return OperationResult.Conflict("Course already passed. Use re-enroll to improve the grade.");
            }

            var prerequisite = courseGroup.Course.PrerequisiteCode;
            if (!string.IsNullOrEmpty(prerequisite))
            {
                var prerequisitePassed = await context.Evaluates.AnyAsync(e =>
                    e.StudentId == request.StudentId &&
                    e.CourseGroup.CourseCode == prerequisite &&
                    !notPassed.Contains(e.LetterGrade));
                if (!prerequisitePassed)
                    return OperationResult.Invalid($"Prerequisite course {prerequisite} must be passed first.");
            }

            // Maximum credit hours for the semester
            await SaveExistingTrackerInfo(request.StudentId, request.SemesterTitle);
            var tracker = await context.studentTrackers.FirstOrDefaultAsync(st =>
                st.StudentId == request.StudentId && st.SemesterTitle == request.SemesterTitle);
            var maximumHours = tracker?.MaximumHours > 0
                ? tracker.MaximumHours
                : CreditHourPolicy.MaximumHours(student.AccumulativeGpa, CreditHourPolicy.IsSummer(request.SemesterTitle));

            var currentHours = await context.Enrolls
                .Where(e => e.StudentId == request.StudentId && e.CourseGroup!.SemesterTitle == request.SemesterTitle)
                .SumAsync(e => e.CourseGroup!.Course!.CreditHours);

            if (currentHours + courseGroup.Course.CreditHours > maximumHours)
                return OperationResult.Invalid(
                    $"Enrolling would bring you to {currentHours + courseGroup.Course.CreditHours} credit hours; the maximum for this semester is {maximumHours}.");

            // Timetable clash
            var newSlots = await GetLectureSlots(context.Lectures.Where(l => l.CourseGroupId == courseGroup.Id));
            var enrolledGroupIds = context.Enrolls
                .Where(e => e.StudentId == request.StudentId && e.CourseGroup!.SemesterTitle == request.SemesterTitle)
                .Select(e => e.CourseGroupId);
            var existingSlots = await GetLectureSlots(context.Lectures.Where(l => enrolledGroupIds.Contains(l.CourseGroupId)));
            var clash = ScheduleClash.FindClash(newSlots, existingSlots);
            if (clash != null)
                return OperationResult.Conflict($"Timetable clash on {clash.Day} ({clash.Start}-{clash.End}) with a course you are already enrolled in.");

            var instructorId = await context.Lectures
                .Where(l => l.CourseGroupId == courseGroup.Id && l.Type == "Lecture")
                .Select(l => (int?)l.InstructorId)
                .FirstOrDefaultAsync();
            if (instructorId == null)
                return OperationResult.Invalid("This course group has no lecture instructor assigned yet.");

            await using var transaction = await context.Database.BeginTransactionAsync();

            // Atomically take a seat only if one is free.
            var seatTaken = await context.CourseGroups
                .Where(cg => cg.Id == courseGroup.Id && cg.CurrentCapacity < cg.Capacity)
                .ExecuteUpdateAsync(s => s.SetProperty(cg => cg.CurrentCapacity, cg => cg.CurrentCapacity + 1));
            if (seatTaken == 0)
                return OperationResult.Conflict("Course is full.");

            context.Enrolls.Add(new Enroll
            {
                StudentId = request.StudentId,
                CourseGroupId = courseGroup.Id
            });

            context.Evaluates.Add(new Evaluate
            {
                InstructorId = instructorId.Value,
                StudentId = request.StudentId,
                CourseGroupId = courseGroup.Id,
                PreFinalGrade = 0,
                MidtermGrade = 0,
                WeekTwelve = 0,
                TotalGrade = 0,
                AbsencePercent = 0,
                LetterGrade = "U",
                FinalGrade = 0
            });

            if (tracker != null)
                tracker.RecordedHours = currentHours + courseGroup.Course.CreditHours;

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            return OperationResult.Ok("Enrolled successfully");
        }

        private static async Task<List<LectureSlot>> GetLectureSlots(IQueryable<Lecture> lectures)
        {
            return await lectures
                .Select(l => new LectureSlot(l.Day, l.IntervalIdFk, l.Interval!.StartInterval, l.Interval.EndInterval))
                .ToListAsync();
        }

        /// <summary>Registration is closed once the semester's end date (if set and parseable) has passed.</summary>
        private static bool IsRegistrationClosed(Semester? semester)
        {
            if (semester?.EndDate == null)
                return false;

            return DateTime.TryParse(semester.EndDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var end)
                   && DateTime.Today > end.Date;
        }
        #endregion

        #region get the Student's Tracker
        public async Task<StudentTrackerDto> GetStudentTracker(int studentId, string semesterTitle)
        {
            var studentTracker = await context.studentTrackers
                .Where(st => st.StudentId == studentId && st.SemesterTitle == semesterTitle)
                .Select(st => new StudentTrackerDto
                {
                    SemesterGPA = st.SemesterGPA,
                    RecordedHours = st.RecordedHours,
                    MaximumHours = st.MaximumHours
                })
                .FirstOrDefaultAsync();

            return studentTracker!;
        }
        #endregion

        #region get enrolled courses by the student
        public async Task<List<EnrolledCoursesDto>> GetEnrolledCourses(int studentId, string semesterTitle)
        {
            var enrolledCourses = await (from c in context.Courses
                                         join cg in context.CourseGroups on c.CourseCode equals cg.CourseCode
                                         join e in context.Enrolls on cg.Id equals e.CourseGroupId
                                         where e.StudentId == studentId && cg.SemesterTitle == semesterTitle
                                         select new EnrolledCoursesDto
                                         {
                                             CourseCode = c.CourseCode,
                                             CourseTitle = c.CourseTitle,
                                             CreditHours = c.CreditHours
                                         }).ToListAsync();

            return enrolledCourses;
        }
        #endregion

        #region withdraw a course that the student is enrolled in
        public async Task<OperationResult> WithdrawCourse(int studentId, string courseCode, string semesterTitle)
        {
            // Find the group the student is actually enrolled in (previously the first group of the course was used).
            var enrollment = await context.Enrolls
                .Include(e => e.CourseGroup)
                    .ThenInclude(cg => cg!.Course)
                .FirstOrDefaultAsync(e =>
                    e.StudentId == studentId &&
                    e.CourseGroup!.CourseCode == courseCode &&
                    e.CourseGroup.SemesterTitle == semesterTitle);

            if (enrollment == null)
            {
                var groupExists = await context.CourseGroups.AnyAsync(cg => cg.CourseCode == courseCode && cg.SemesterTitle == semesterTitle);
                return groupExists
                    ? OperationResult.NotFound("Not enrolled in the course.")
                    : OperationResult.NotFound("Course group not found.");
            }

            var courseGroupId = enrollment.CourseGroupId;

            await using var transaction = await context.Database.BeginTransactionAsync();

            var evaluation = await context.Evaluates
                .FirstOrDefaultAsync(e => e.StudentId == studentId && e.CourseGroupId == courseGroupId);
            if (evaluation != null)
                evaluation.LetterGrade = "W";

            context.Enrolls.Remove(enrollment);

            var tracker = await context.studentTrackers
                .FirstOrDefaultAsync(st => st.StudentId == studentId && st.SemesterTitle == semesterTitle);
            if (tracker != null)
                tracker.RecordedHours = Math.Max(0, tracker.RecordedHours - (enrollment.CourseGroup?.Course?.CreditHours ?? 0));

            await context.SaveChangesAsync();

            await context.CourseGroups
                .Where(cg => cg.Id == courseGroupId && cg.CurrentCapacity > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(cg => cg.CurrentCapacity, cg => cg.CurrentCapacity - 1));

            await transaction.CommitAsync();

            return OperationResult.Ok("Withdrawn successfully");
        }
        #endregion

        #region get the student's results for a specific semester
        public async Task<StudentResultsDto> GetStudentResults(int studentId, string semesterTitle)
        {
            var studentResults = await context.Evaluates
                .Where(e => e.StudentId == studentId && e.CourseGroup.SemesterTitle == semesterTitle && e.LetterGrade != "W")
                .Select(e => new StudentListResultsDto
                {
                    CourseTitle = e.CourseGroup.Course!.CourseTitle,
                    CreditHours = e.CourseGroup.Course.CreditHours,
                    MidTermGrade = e.MidtermGrade,
                    PreFinalGrade = e.PreFinalGrade,
                    WeekTwelve = e.WeekTwelve,
                    LetterGrade = e.LetterGrade,
                    GradePoint = e.PointsGrade
                })
                .ToListAsync();

            // Semester GPA: grade points weighted by credit hours, ignoring ungraded ("U") courses.
            var graded = studentResults.Where(sr => sr.LetterGrade != "U").ToList();
            var totalCreditHours = graded.Sum(sr => sr.CreditHours);
            var semesterGPA = totalCreditHours != 0
                ? Math.Round(graded.Sum(sr => sr.GradePoint * sr.CreditHours) / totalCreditHours, 2)
                : 0;

            var existingTrackerEntry = await context.studentTrackers.FirstOrDefaultAsync(entry =>
                entry.StudentId == studentId && entry.SemesterTitle == semesterTitle);

            if (existingTrackerEntry == null)
            {
                context.studentTrackers.Add(new StudentTracker
                {
                    StudentId = studentId,
                    SemesterTitle = semesterTitle,
                    SemesterGPA = semesterGPA,
                });
            }
            else
            {
                existingTrackerEntry.SemesterGPA = semesterGPA;
            }

            var accumulativeGPA = await CalculateAccumulativeGPA(studentId);
            var student = await context.Students.FirstOrDefaultAsync(s => s.Id == studentId);
            if (student != null)
            {
                student.AccumulativeGpa = accumulativeGPA;
            }
            await context.SaveChangesAsync();

            return new StudentResultsDto
            {
                AccumulativeGPA = accumulativeGPA,
                SemesterGPA = semesterGPA,
                StudentListResults = studentResults
            };
        }
        #endregion

        #region function return accumulative GPA
        public async Task<decimal> CalculateAccumulativeGPA(int studentId)
        {
            var allStudentResults = await context.Evaluates
                .Where(e => e.StudentId == studentId && e.LetterGrade != "W" && e.LetterGrade != "U")
                .Select(e => new
                {
                    CreditHours = e.CourseGroup.Course!.CreditHours,
                    GradePoint = e.PointsGrade
                })
                .ToListAsync();

            var totalCreditHours = allStudentResults.Sum(sr => sr.CreditHours);
            var accumulativeGPA = totalCreditHours != 0
                ? allStudentResults.Sum(sr => sr.GradePoint * sr.CreditHours) / totalCreditHours
                : 0;

            return Math.Round(accumulativeGPA, 2);
        }
        #endregion

        #region Get The student Finished Courses and Unfinished courses for a specific student
        public async Task<StudentFinishedCoursesDto> GetStudentFinishedCoursesAndUnfinishedCourses(int studentId)
        {
            var notPassed = GradingPolicy.NotPassedLetters;

            var passedEvaluations = await context.Evaluates
                .Where(e => e.StudentId == studentId && !notPassed.Contains(e.LetterGrade))
                .Select(e => new
                {
                    e.CourseGroup.Course!.CourseCode,
                    e.CourseGroup.Course.CourseTitle,
                    e.CourseGroup.Course.CreditHours,
                    e.PointsGrade,
                    e.LetterGrade
                })
                .ToListAsync();

            // Keep the best attempt of each course.
            var studentFinishedCourses = passedEvaluations
                .GroupBy(e => new { e.CourseCode, e.CourseTitle, e.CreditHours })
                .Select(g =>
                {
                    var best = g.OrderByDescending(e => e.PointsGrade).First();
                    return new FinishedCourseDto
                    {
                        CourseCode = g.Key.CourseCode,
                        CourseTitle = g.Key.CourseTitle,
                        PointsGrade = best.PointsGrade,
                        LetterGrade = best.LetterGrade,
                        CreditHours = g.Key.CreditHours
                    };
                })
                .ToList();

            var finishedCourseCodes = studentFinishedCourses.Select(f => f.CourseCode).ToList();
            var studentUnfinishedCourses = await context.Courses
                .Where(c => !finishedCourseCodes.Contains(c.CourseCode))
                .Select(c => new UnfinishedCourseDto
                {
                    CourseCode = c.CourseCode,
                    CourseTitle = c.CourseTitle,
                    preCourse = c.PrerequisiteCode,
                    CreditHours = c.CreditHours
                })
               .ToListAsync();

            return new StudentFinishedCoursesDto
            {
                FinishedCourses = studentFinishedCourses,
                UnfinishedCourses = studentUnfinishedCourses,
                FinishedCreditHours = studentFinishedCourses.Sum(c => c.CreditHours),
            };
        }
        #endregion

        #region get the data of the specific course to re-enroll in it
        public async Task<List<CourseDataDto>> GetCourseDataForReEnrollement(string courseCode, string semesterTitle, int studentId)
        {
            return await (from c in context.Courses
                          join cg in context.CourseGroups on c.CourseCode equals cg.CourseCode
                          join l in context.Lectures on cg.Id equals l.CourseGroupId
                          join i in context.Intervals on l.IntervalIdFk equals i.Id
                          where c.CourseCode == courseCode && cg.SemesterTitle == semesterTitle && l.Type == "Lecture"
                          select new CourseDataDto
                          {
                              CourseCode = c.CourseCode,
                              CourseTitle = c.CourseTitle,
                              CourseGroups = cg.Group,
                              CreditHours = c.CreditHours,
                              PrerequisiteCourseCode = c.PrerequisiteCode,
                              LectureDay = l.Day,
                              LectureStartTime = i.StartInterval,
                              LectureEndTime = i.EndInterval
                          }).ToListAsync();
        }
        #endregion

        #region post re-enroll in a course
        /// <summary>Re-enrolls in a course to improve the grade; the same checks as enrollment apply.</summary>
        public Task<OperationResult> ReEnrollInCourse(EnrollmentRequestDto enrollmentRequestDto) =>
            EnrollAsync(enrollmentRequestDto, allowRetakeOfPassedCourse: true);
        #endregion
    }
}
