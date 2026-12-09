using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace CHS.BLL.Services
{
    public interface IPeopleService
    {
        Task<PagedResult<StudentDto>> GetStudentsAsync(StudentQuery query, PageRequest page, CancellationToken ct = default);
        Task<Result<StudentDetailsDto>> GetStudentAsync(int id, CancellationToken ct = default);
        Task<Result<StudentDto>> CreateStudentAsync(StudentRequest request, CancellationToken ct = default);
        Task<Result<StudentDto>> UpdateStudentAsync(int id, StudentRequest request, CancellationToken ct = default);
        Task<Result> DeleteStudentAsync(int id, CancellationToken ct = default);

        Task<PagedResult<InstructorDto>> GetInstructorsAsync(int? departmentId, string? search, PageRequest page, CancellationToken ct = default);
        Task<Result<InstructorDto>> GetInstructorAsync(int id, CancellationToken ct = default);
        Task<Result<InstructorDto>> CreateInstructorAsync(InstructorRequest request, CancellationToken ct = default);
        Task<Result<InstructorDto>> UpdateInstructorAsync(int id, InstructorRequest request, CancellationToken ct = default);
        Task<Result> DeleteInstructorAsync(int id, CancellationToken ct = default);
        Task<PagedResult<StudentDto>> GetAdviseesAsync(int instructorId, PageRequest page, CancellationToken ct = default);

        Task<Result<IReadOnlyList<HoldDto>>> GetHoldsAsync(int studentId, bool activeOnly, CancellationToken ct = default);
        Task<Result<HoldDto>> PlaceHoldAsync(int studentId, HoldRequest request, string? placedBy, CancellationToken ct = default);
        Task<Result> ReleaseHoldAsync(int studentId, int holdId, string? releasedBy, CancellationToken ct = default);

        Task<PagedResult<AuditEntryDto>> GetAuditTrailAsync(string? entityName, string? entityKey, PageRequest page, CancellationToken ct = default);
    }

    public sealed class PeopleService : IPeopleService
    {
        private readonly AppDbContext db;
        private readonly INotificationService notifications;
        private readonly IOutbox outbox;
        private readonly TimeProvider clock;

        public PeopleService(AppDbContext db, INotificationService notifications, IOutbox outbox, TimeProvider clock)
        {
            this.db = db;
            this.notifications = notifications;
            this.outbox = outbox;
            this.clock = clock;
        }

        #region Students
        internal static IQueryable<StudentDto> StudentProjection(IQueryable<Student> source) =>
            source.AsNoTracking().Select(s => new StudentDto(s.Id, s.StudentNumber, s.FullName, s.Email, s.Phone,
                s.ProgramId, s.Program!.Name, s.AdvisorId, s.Advisor != null ? s.Advisor.FullName : null,
                s.AdmissionYear, s.Status, s.CumulativeGpa, s.EarnedCreditHours, s.Standing,
                // Bylaw art. 28: the level set at the start of the academic year.
                s.Level,
                s.WarningCount, s.SecondaryTrack, s.IsAuditor, s.ProgramChanges,
                // Bylaw art. 28 rating (same thresholds as RatingPolicy).
                s.CumulativeGpa >= 3.5m ? "Excellent" : s.CumulativeGpa >= 3.0m ? "VeryGood" : s.CumulativeGpa >= 2.5m ? "Good"
                    : s.CumulativeGpa >= 2.0m ? "Pass" : s.CumulativeGpa >= 1.0m ? "Weak" : "VeryWeak",
                s.FailedAtPreviousInstitution));

        public Task<PagedResult<StudentDto>> GetStudentsAsync(StudentQuery query, PageRequest page, CancellationToken ct = default)
        {
            var students = db.Students.AsQueryable();
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim();
                students = students.Where(s => s.StudentNumber.Contains(term) || s.FullName.Contains(term) || s.Email.Contains(term));
            }
            if (query.ProgramId != null)
                students = students.Where(s => s.ProgramId == query.ProgramId);
            if (query.AdvisorId != null)
                students = students.Where(s => s.AdvisorId == query.AdvisorId);
            if (query.Status != null)
                students = students.Where(s => s.Status == query.Status);
            if (query.Standing != null)
                students = students.Where(s => s.Standing == query.Standing);

            return StudentProjection(students.OrderBy(s => s.StudentNumber)).ToPagedAsync(page, ct);
        }

        public async Task<Result<StudentDetailsDto>> GetStudentAsync(int id, CancellationToken ct = default)
        {
            var summary = await StudentProjection(db.Students.Where(s => s.Id == id)).FirstOrDefaultAsync(ct);
            if (summary == null)
                return Result<StudentDetailsDto>.NotFound("Student not found.");

            var extra = await db.Students.AsNoTracking().Where(s => s.Id == id)
                .Select(s => new { s.NationalId, s.DateOfBirth, HasHolds = s.Holds.Any(h => h.ReleasedAt == null) })
                .FirstAsync(ct);
            return Result<StudentDetailsDto>.Ok(new StudentDetailsDto(summary, extra.NationalId, extra.DateOfBirth, extra.HasHolds));
        }

        public async Task<Result<StudentDto>> CreateStudentAsync(StudentRequest request, CancellationToken ct = default)
        {
            var student = new Student();
            var check = await ApplyStudentAsync(student, request, null, ct);
            if (check != null)
                return check;

            db.Students.Add(student);
            outbox.Add(OutboxTypes.StudentChanged, new { Action = "created", student.StudentNumber, student.Email });
            await db.SaveChangesAsync(ct);
            return Result<StudentDto>.Created(await StudentProjection(db.Students.Where(s => s.Id == student.Id)).FirstAsync(ct));
        }

        public async Task<Result<StudentDto>> UpdateStudentAsync(int id, StudentRequest request, CancellationToken ct = default)
        {
            var student = await db.Students.FindAsync(new object[] { id }, ct);
            if (student == null)
                return Result<StudentDto>.NotFound("Student not found.");

            var check = await ApplyStudentAsync(student, request, id, ct);
            if (check != null)
                return check;

            outbox.Add(OutboxTypes.StudentChanged, new { Action = "updated", StudentId = id, student.StudentNumber, student.Email, Status = student.Status.ToString() });
            await db.SaveChangesAsync(ct);
            return Result<StudentDto>.Ok(await StudentProjection(db.Students.Where(s => s.Id == id)).FirstAsync(ct));
        }

        internal async Task<Result?> ApplyStudentAsync(Student student, StudentRequest r, int? id, CancellationToken ct)
        {
            var number = r.StudentNumber.Trim();
            var email = r.Email.Trim().ToLowerInvariant();
            if (await db.Students.AnyAsync(s => s.StudentNumber == number && s.Id != id, ct))
                return Result.Conflict($"Student number {number} is already used.");
            if (await db.Students.AnyAsync(s => s.Email == email && s.Id != id, ct))
                return Result.Conflict($"Email {email} is already used.");
            if (!await db.Programs.AnyAsync(p => p.Id == r.ProgramId, ct))
                return Result.NotFound("Program not found.");
            if (r.AdvisorId != null && !await db.Instructors.AnyAsync(i => i.Id == r.AdvisorId, ct))
                return Result.NotFound("Advisor not found.");

            // Bylaw art. 3: a student can change program at most twice.
            if (id != null && student.ProgramId != r.ProgramId)
            {
                if (student.ProgramChanges >= TransferPolicy.MaximumProgramChanges)
                    return Result.Conflict($"The student has already changed program {TransferPolicy.MaximumProgramChanges} times, the most allowed.");
                student.ProgramChanges++;
            }

            student.StudentNumber = number;
            student.FullName = r.FullName.Trim();
            student.Email = email;
            student.NationalId = r.NationalId?.Trim();
            student.DateOfBirth = r.DateOfBirth;
            student.Phone = r.Phone?.Trim();
            student.ProgramId = r.ProgramId;
            student.AdvisorId = r.AdvisorId;
            student.AdmissionYear = r.AdmissionYear;
            student.Status = r.Status;
            student.SecondaryTrack = r.SecondaryTrack;
            student.IsAuditor = r.IsAuditor;
            student.FailedAtPreviousInstitution = r.FailedAtPreviousInstitution;
            return null;
        }

        public async Task<Result> DeleteStudentAsync(int id, CancellationToken ct = default)
        {
            var student = await db.Students.FindAsync(new object[] { id }, ct);
            if (student == null)
                return Result.NotFound("Student not found.");
            if (await db.Enrollments.AnyAsync(e => e.StudentId == id, ct))
                return Result.Conflict("The student has an academic record. Change the status (e.g. Withdrawn) instead of deleting.");

            db.Holds.RemoveRange(db.Holds.Where(h => h.StudentId == id));
            db.WaitlistEntries.RemoveRange(db.WaitlistEntries.Where(w => w.StudentId == id));
            db.Students.Remove(student);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Instructors
        private static IQueryable<InstructorDto> InstructorProjection(IQueryable<Instructor> source) =>
            source.AsNoTracking().Select(i => new InstructorDto(i.Id, i.FullName, i.Email, i.Rank, i.DepartmentId, i.Department!.Name));

        public Task<PagedResult<InstructorDto>> GetInstructorsAsync(int? departmentId, string? search, PageRequest page, CancellationToken ct = default)
        {
            var instructors = db.Instructors.AsQueryable();
            if (departmentId != null)
                instructors = instructors.Where(i => i.DepartmentId == departmentId);
            if (!string.IsNullOrWhiteSpace(search))
                instructors = instructors.Where(i => i.FullName.Contains(search.Trim()) || i.Email.Contains(search.Trim()));
            return InstructorProjection(instructors.OrderBy(i => i.FullName)).ToPagedAsync(page, ct);
        }

        public async Task<Result<InstructorDto>> GetInstructorAsync(int id, CancellationToken ct = default)
        {
            var dto = await InstructorProjection(db.Instructors.Where(i => i.Id == id)).FirstOrDefaultAsync(ct);
            return dto == null ? Result<InstructorDto>.NotFound("Instructor not found.") : Result<InstructorDto>.Ok(dto);
        }

        public async Task<Result<InstructorDto>> CreateInstructorAsync(InstructorRequest request, CancellationToken ct = default)
        {
            var instructor = new Instructor();
            var check = await ApplyInstructorAsync(instructor, request, null, ct);
            if (check != null)
                return check;

            db.Instructors.Add(instructor);
            await db.SaveChangesAsync(ct);
            return Result<InstructorDto>.Created((await GetInstructorAsync(instructor.Id, ct)).Value!);
        }

        public async Task<Result<InstructorDto>> UpdateInstructorAsync(int id, InstructorRequest request, CancellationToken ct = default)
        {
            var instructor = await db.Instructors.FindAsync(new object[] { id }, ct);
            if (instructor == null)
                return Result<InstructorDto>.NotFound("Instructor not found.");

            var check = await ApplyInstructorAsync(instructor, request, id, ct);
            if (check != null)
                return check;

            await db.SaveChangesAsync(ct);
            return await GetInstructorAsync(id, ct);
        }

        private async Task<Result?> ApplyInstructorAsync(Instructor instructor, InstructorRequest r, int? id, CancellationToken ct)
        {
            var email = r.Email.Trim().ToLowerInvariant();
            if (await db.Instructors.AnyAsync(i => i.Email == email && i.Id != id, ct))
                return Result.Conflict($"Email {email} is already used.");
            if (!await db.Departments.AnyAsync(d => d.Id == r.DepartmentId, ct))
                return Result.NotFound("Department not found.");

            instructor.FullName = r.FullName.Trim();
            instructor.Email = email;
            instructor.Rank = r.Rank;
            instructor.DepartmentId = r.DepartmentId;
            return null;
        }

        public async Task<Result> DeleteInstructorAsync(int id, CancellationToken ct = default)
        {
            var instructor = await db.Instructors.FindAsync(new object[] { id }, ct);
            if (instructor == null)
                return Result.NotFound("Instructor not found.");
            if (await db.SectionMeetings.AnyAsync(m => m.InstructorId == id, ct) ||
                await db.Students.AnyAsync(s => s.AdvisorId == id, ct) ||
                await db.Departments.AnyAsync(d => d.HeadInstructorId == id, ct))
                return Result.Conflict("The instructor teaches sections, advises students or heads a department.");

            db.Instructors.Remove(instructor);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public Task<PagedResult<StudentDto>> GetAdviseesAsync(int instructorId, PageRequest page, CancellationToken ct = default) =>
            StudentProjection(db.Students.Where(s => s.AdvisorId == instructorId).OrderBy(s => s.StudentNumber)).ToPagedAsync(page, ct);
        #endregion

        #region Holds
        private static HoldDto ToDto(Hold h) => new(h.Id, h.StudentId, h.Type, h.Reason, h.BlocksRegistration, h.PlacedAt, h.PlacedBy, h.ReleasedAt, h.ReleasedBy);

        public async Task<Result<IReadOnlyList<HoldDto>>> GetHoldsAsync(int studentId, bool activeOnly, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<HoldDto>>.NotFound("Student not found.");

            var holds = await db.Holds.AsNoTracking()
                .Where(h => h.StudentId == studentId && (!activeOnly || h.ReleasedAt == null))
                .OrderByDescending(h => h.Id)
                .ToListAsync(ct);
            return Result<IReadOnlyList<HoldDto>>.Ok(holds.Select(ToDto).ToList());
        }

        public async Task<Result<HoldDto>> PlaceHoldAsync(int studentId, HoldRequest request, string? placedBy, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<HoldDto>.NotFound("Student not found.");

            var hold = new Hold
            {
                StudentId = studentId,
                Type = request.Type,
                Reason = request.Reason.Trim(),
                BlocksRegistration = request.BlocksRegistration,
                PlacedAt = clock.GetUtcNow(),
                PlacedBy = placedBy
            };
            db.Holds.Add(hold);
            await notifications.NotifyStudentAsync(studentId, "A hold was placed on your account",
                $"{request.Type} hold: {hold.Reason}." + (hold.BlocksRegistration ? " You cannot register until it is released." : ""), ct);
            outbox.Add(OutboxTypes.HoldChanged, new { Action = "placed", StudentId = studentId, Type = request.Type.ToString(), hold.BlocksRegistration });
            await db.SaveChangesAsync(ct);
            return Result<HoldDto>.Created(ToDto(hold));
        }

        public async Task<Result> ReleaseHoldAsync(int studentId, int holdId, string? releasedBy, CancellationToken ct = default)
        {
            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId && h.StudentId == studentId, ct);
            if (hold == null)
                return Result.NotFound("Hold not found.");
            if (hold.ReleasedAt != null)
                return Result.Conflict("The hold was already released.");

            hold.ReleasedAt = clock.GetUtcNow();
            hold.ReleasedBy = releasedBy;
            await notifications.NotifyStudentAsync(studentId, "A hold was released", $"Your {hold.Type} hold has been released.", ct);
            outbox.Add(OutboxTypes.HoldChanged, new { Action = "released", StudentId = studentId, Type = hold.Type.ToString() });
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        public Task<PagedResult<AuditEntryDto>> GetAuditTrailAsync(string? entityName, string? entityKey, PageRequest page, CancellationToken ct = default)
        {
            var entries = db.AuditEntries.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(entityName))
                entries = entries.Where(a => a.EntityName == entityName);
            if (!string.IsNullOrWhiteSpace(entityKey))
                entries = entries.Where(a => a.EntityKey == entityKey);

            return entries.OrderByDescending(a => a.Id)
                .Select(a => new AuditEntryDto(a.Id, a.EntityName, a.EntityKey, a.Action, a.Changes, a.UserName, a.Reason, a.Timestamp))
                .ToPagedAsync(page, ct);
        }
    }
}
