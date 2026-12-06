using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace CHS.BLL.Services
{
    public interface ISchedulingService
    {
        Task<IReadOnlyList<SemesterDto>> GetSemestersAsync(CancellationToken ct = default);
        Task<Result<SemesterDto>> GetSemesterAsync(int id, CancellationToken ct = default);
        Task<SemesterDto?> GetCurrentSemesterAsync(CancellationToken ct = default);
        Task<Result<SemesterDto>> CreateSemesterAsync(SemesterRequest request, CancellationToken ct = default);
        Task<Result<SemesterDto>> UpdateSemesterAsync(int id, SemesterRequest request, CancellationToken ct = default);

        Task<IReadOnlyList<RoomDto>> GetRoomsAsync(CancellationToken ct = default);
        Task<Result<RoomDto>> CreateRoomAsync(RoomRequest request, CancellationToken ct = default);
        Task<Result<RoomDto>> UpdateRoomAsync(int id, RoomRequest request, CancellationToken ct = default);
        Task<Result> DeleteRoomAsync(int id, CancellationToken ct = default);

        Task<PagedResult<SectionDto>> GetSectionsAsync(SectionQuery query, PageRequest page, CancellationToken ct = default);
        Task<Result<SectionDto>> GetSectionAsync(int id, CancellationToken ct = default);
        Task<Result<SectionDto>> CreateSectionAsync(SectionRequest request, CancellationToken ct = default);
        Task<Result<SectionDto>> UpdateSectionAsync(int id, SectionUpdateRequest request, CancellationToken ct = default);
        Task<Result> DeleteSectionAsync(int id, CancellationToken ct = default);
        Task<Result<MeetingDto>> AddMeetingAsync(int sectionId, MeetingRequest request, CancellationToken ct = default);
        Task<Result> RemoveMeetingAsync(int sectionId, int meetingId, CancellationToken ct = default);

        Task<IReadOnlyList<TimetableEntryDto>> GetInstructorTimetableAsync(int instructorId, int semesterId, CancellationToken ct = default);
        Task<IReadOnlyList<TimetableEntryDto>> GetStudentTimetableAsync(int studentId, int semesterId, CancellationToken ct = default);
    }

    public sealed class SchedulingService : ISchedulingService
    {
        private readonly AppDbContext db;
        private readonly TimeProvider clock;

        public SchedulingService(AppDbContext db, TimeProvider clock)
        {
            this.db = db;
            this.clock = clock;
        }

        #region Semesters
        private static SemesterDto ToDto(Semester s) => new(s.Id, s.Name, s.Term, s.Year, s.StartDate, s.EndDate,
            s.RegistrationStart, s.RegistrationEnd, s.AddDropDeadline, s.WithdrawDeadline);

        public async Task<IReadOnlyList<SemesterDto>> GetSemestersAsync(CancellationToken ct = default) =>
            (await db.Semesters.AsNoTracking().OrderByDescending(s => s.StartDate).ToListAsync(ct)).Select(ToDto).ToList();

        public async Task<Result<SemesterDto>> GetSemesterAsync(int id, CancellationToken ct = default)
        {
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
            return semester == null ? Result<SemesterDto>.NotFound("Semester not found.") : Result<SemesterDto>.Ok(ToDto(semester));
        }

        /// <summary>The semester running today, or else the next one to start.</summary>
        public async Task<SemesterDto?> GetCurrentSemesterAsync(CancellationToken ct = default)
        {
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var semester = await db.Semesters.AsNoTracking()
                               .Where(s => s.EndDate >= today)
                               .OrderBy(s => s.StartDate)
                               .FirstOrDefaultAsync(ct);
            return semester == null ? null : ToDto(semester);
        }

        public async Task<Result<SemesterDto>> CreateSemesterAsync(SemesterRequest request, CancellationToken ct = default)
        {
            var semester = new Semester();
            var check = await ApplySemesterAsync(semester, request, null, ct);
            if (check != null)
                return check;

            db.Semesters.Add(semester);
            await db.SaveChangesAsync(ct);
            return Result<SemesterDto>.Created(ToDto(semester));
        }

        public async Task<Result<SemesterDto>> UpdateSemesterAsync(int id, SemesterRequest request, CancellationToken ct = default)
        {
            var semester = await db.Semesters.FindAsync(new object[] { id }, ct);
            if (semester == null)
                return Result<SemesterDto>.NotFound("Semester not found.");

            var check = await ApplySemesterAsync(semester, request, id, ct);
            if (check != null)
                return check;

            await db.SaveChangesAsync(ct);
            return Result<SemesterDto>.Ok(ToDto(semester));
        }

        private async Task<Result?> ApplySemesterAsync(Semester semester, SemesterRequest r, int? id, CancellationToken ct)
        {
            var name = r.Name.Trim();
            if (await db.Semesters.AnyAsync(s => s.Name == name && s.Id != id, ct))
                return Result.Conflict($"A semester named {name} already exists.");
            if (await db.Semesters.AnyAsync(s => s.Year == r.Year && s.Term == r.Term && s.Id != id, ct))
                return Result.Conflict($"{r.Term} {r.Year} already exists.");

            semester.Name = name;
            semester.Term = r.Term;
            semester.Year = r.Year;
            semester.StartDate = r.StartDate;
            semester.EndDate = r.EndDate;
            semester.RegistrationStart = r.RegistrationStart;
            semester.RegistrationEnd = r.RegistrationEnd;
            semester.AddDropDeadline = r.AddDropDeadline;
            semester.WithdrawDeadline = r.WithdrawDeadline;
            return null;
        }
        #endregion

        #region Rooms
        public async Task<IReadOnlyList<RoomDto>> GetRoomsAsync(CancellationToken ct = default) =>
            await db.Rooms.AsNoTracking().OrderBy(r => r.Name).Select(r => new RoomDto(r.Id, r.Name, r.Building, r.Capacity, r.Type)).ToListAsync(ct);

        public async Task<Result<RoomDto>> CreateRoomAsync(RoomRequest request, CancellationToken ct = default)
        {
            var name = request.Name.Trim();
            if (await db.Rooms.AnyAsync(r => r.Name == name, ct))
                return Result<RoomDto>.Conflict($"Room {name} already exists.");

            var room = new Room { Name = name, Building = request.Building?.Trim(), Capacity = request.Capacity, Type = request.Type };
            db.Rooms.Add(room);
            await db.SaveChangesAsync(ct);
            return Result<RoomDto>.Created(new RoomDto(room.Id, room.Name, room.Building, room.Capacity, room.Type));
        }

        public async Task<Result<RoomDto>> UpdateRoomAsync(int id, RoomRequest request, CancellationToken ct = default)
        {
            var room = await db.Rooms.FindAsync(new object[] { id }, ct);
            if (room == null)
                return Result<RoomDto>.NotFound("Room not found.");

            var name = request.Name.Trim();
            if (await db.Rooms.AnyAsync(r => r.Name == name && r.Id != id, ct))
                return Result<RoomDto>.Conflict($"Room {name} already exists.");

            var largestSection = await db.SectionMeetings.Where(m => m.RoomId == id).Select(m => (int?)m.Section!.Capacity).MaxAsync(ct) ?? 0;
            if (request.Capacity < largestSection)
                return Result<RoomDto>.Conflict($"A section of {largestSection} students meets in this room.");

            room.Name = name;
            room.Building = request.Building?.Trim();
            room.Capacity = request.Capacity;
            room.Type = request.Type;
            await db.SaveChangesAsync(ct);
            return Result<RoomDto>.Ok(new RoomDto(room.Id, room.Name, room.Building, room.Capacity, room.Type));
        }

        public async Task<Result> DeleteRoomAsync(int id, CancellationToken ct = default)
        {
            var room = await db.Rooms.FindAsync(new object[] { id }, ct);
            if (room == null)
                return Result.NotFound("Room not found.");
            if (await db.SectionMeetings.AnyAsync(m => m.RoomId == id, ct))
                return Result.Conflict("Classes are scheduled in this room.");

            db.Rooms.Remove(room);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Sections
        internal static IQueryable<SectionDto> SectionProjection(IQueryable<Section> source) =>
            source.Select(s => new SectionDto(s.Id, s.CourseId, s.Course!.Code, s.Course.Title, s.Course.CreditHours,
                s.SemesterId, s.Semester!.Name, s.Code, s.Capacity, s.EnrolledCount,
                s.Waitlist.Count(w => w.Status == WaitlistStatus.Waiting), s.GradeStatus,
                s.Meetings.OrderBy(m => m.Day).ThenBy(m => m.StartTime)
                    .Select(m => new MeetingDto(m.Id, m.Type, m.Day, m.StartTime, m.EndTime, m.RoomId, m.Room!.Name, m.InstructorId, m.Instructor!.FullName))
                    .ToList(),
                s.MinimumEnrollment, s.IsCancelled, s.DeliveryMode, s.FaceToFacePercent, s.FinalExamAt, s.FinalExamOnline));

        public Task<PagedResult<SectionDto>> GetSectionsAsync(SectionQuery query, PageRequest page, CancellationToken ct = default)
        {
            var sections = db.Sections.AsNoTracking();
            if (query.SemesterId != null)
                sections = sections.Where(s => s.SemesterId == query.SemesterId);
            if (query.CourseId != null)
                sections = sections.Where(s => s.CourseId == query.CourseId);
            if (query.InstructorId != null)
                sections = sections.Where(s => s.Meetings.Any(m => m.InstructorId == query.InstructorId));
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim();
                sections = sections.Where(s => s.Course!.Code.Contains(term) || s.Course.Title.Contains(term));
            }

            return SectionProjection(sections.OrderBy(s => s.Course!.Code).ThenBy(s => s.Code)).ToPagedAsync(page, ct);
        }

        public async Task<Result<SectionDto>> GetSectionAsync(int id, CancellationToken ct = default)
        {
            var dto = await SectionProjection(db.Sections.AsNoTracking().Where(s => s.Id == id)).FirstOrDefaultAsync(ct);
            return dto == null ? Result<SectionDto>.NotFound("Section not found.") : Result<SectionDto>.Ok(dto);
        }

        public async Task<Result<SectionDto>> CreateSectionAsync(SectionRequest request, CancellationToken ct = default)
        {
            var course = await db.Courses.FindAsync(new object[] { request.CourseId }, ct);
            if (course == null)
                return Result<SectionDto>.NotFound("Course not found.");
            if (!course.IsActive)
                return Result<SectionDto>.Invalid("The course is inactive.");
            if (!await db.Semesters.AnyAsync(s => s.Id == request.SemesterId, ct))
                return Result<SectionDto>.NotFound("Semester not found.");

            var code = request.Code.Trim().ToUpperInvariant();
            if (await db.Sections.AnyAsync(s => s.CourseId == request.CourseId && s.SemesterId == request.SemesterId && s.Code == code, ct))
                return Result<SectionDto>.Conflict($"Section {code} already exists for this course and semester.");

            var section = new Section { CourseId = request.CourseId, SemesterId = request.SemesterId, Code = code, Capacity = request.Capacity };
            ApplySettings(section, request);
            db.Sections.Add(section);
            await db.SaveChangesAsync(ct);
            return Result<SectionDto>.Created((await GetSectionAsync(section.Id, ct)).Value!);
        }

        public async Task<Result<SectionDto>> UpdateSectionAsync(int id, SectionUpdateRequest request, CancellationToken ct = default)
        {
            var section = await db.Sections.FindAsync(new object[] { id }, ct);
            if (section == null)
                return Result<SectionDto>.NotFound("Section not found.");

            var code = request.Code.Trim().ToUpperInvariant();
            if (await db.Sections.AnyAsync(s => s.CourseId == section.CourseId && s.SemesterId == section.SemesterId && s.Code == code && s.Id != id, ct))
                return Result<SectionDto>.Conflict($"Section {code} already exists for this course and semester.");
            if (request.Capacity < section.EnrolledCount)
                return Result<SectionDto>.Conflict($"{section.EnrolledCount} students are already enrolled.");

            var smallestRoom = await db.SectionMeetings.Where(m => m.SectionId == id).Select(m => (int?)m.Room!.Capacity).MinAsync(ct);
            if (smallestRoom != null && request.Capacity > smallestRoom)
                return Result<SectionDto>.Conflict($"A room used by this section only holds {smallestRoom} students.");

            section.Code = code;
            section.Capacity = request.Capacity;
            ApplySettings(section, request);
            await db.SaveChangesAsync(ct);
            return await GetSectionAsync(id, ct);
        }

        private static void ApplySettings(Section section, SectionSettings request)
        {
            section.MinimumEnrollment = request.MinimumEnrollment;
            section.DeliveryMode = request.DeliveryMode;
            section.FaceToFacePercent = request.DeliveryMode == DeliveryMode.Hybrid ? request.FaceToFacePercent : null;
            section.FinalExamAt = request.FinalExamAt;
            section.FinalExamOnline = request.FinalExamOnline;
        }

        public async Task<Result> DeleteSectionAsync(int id, CancellationToken ct = default)
        {
            var section = await db.Sections.FindAsync(new object[] { id }, ct);
            if (section == null)
                return Result.NotFound("Section not found.");
            if (await db.Enrollments.AnyAsync(e => e.SectionId == id, ct) || await db.WaitlistEntries.AnyAsync(w => w.SectionId == id, ct))
                return Result.Conflict("Students have enrolled in or are waiting for this section.");

            db.Sections.Remove(section);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<Result<MeetingDto>> AddMeetingAsync(int sectionId, MeetingRequest request, CancellationToken ct = default)
        {
            var section = await db.Sections.FindAsync(new object[] { sectionId }, ct);
            if (section == null)
                return Result<MeetingDto>.NotFound("Section not found.");

            var room = await db.Rooms.FindAsync(new object[] { request.RoomId }, ct);
            if (room == null)
                return Result<MeetingDto>.NotFound("Room not found.");
            if (room.Capacity < section.Capacity)
                return Result<MeetingDto>.Conflict($"Room {room.Name} holds {room.Capacity} students but the section has {section.Capacity} seats.");

            var instructor = await db.Instructors.FindAsync(new object[] { request.InstructorId }, ct);
            if (instructor == null)
                return Result<MeetingDto>.NotFound("Instructor not found.");

            var block = new TimeBlock(request.Day, request.StartTime, request.EndTime);
            var sameDay = await db.SectionMeetings.AsNoTracking()
                .Where(m => m.Section!.SemesterId == section.SemesterId && m.Day == request.Day &&
                            (m.InstructorId == request.InstructorId || m.RoomId == request.RoomId || m.SectionId == sectionId))
                .Select(m => new { m.InstructorId, m.RoomId, m.SectionId, m.StartTime, m.EndTime, Course = m.Section!.Course!.Code, SectionCode = m.Section.Code })
                .ToListAsync(ct);

            foreach (var m in sameDay.Where(m => block.Overlaps(new TimeBlock(request.Day, m.StartTime, m.EndTime))))
            {
                if (m.InstructorId == request.InstructorId)
                    return Result<MeetingDto>.Conflict($"{instructor.FullName} already teaches {m.Course} ({m.SectionCode}) at {block}.");
                if (m.RoomId == request.RoomId)
                    return Result<MeetingDto>.Conflict($"Room {room.Name} is already used by {m.Course} ({m.SectionCode}) at {block}.");
                return Result<MeetingDto>.Conflict($"This section already meets at {block}.");
            }

            var meeting = new SectionMeeting
            {
                SectionId = sectionId,
                Type = request.Type,
                Day = request.Day,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                RoomId = request.RoomId,
                InstructorId = request.InstructorId
            };
            db.SectionMeetings.Add(meeting);
            await db.SaveChangesAsync(ct);

            return Result<MeetingDto>.Created(new MeetingDto(meeting.Id, meeting.Type, meeting.Day, meeting.StartTime, meeting.EndTime,
                room.Id, room.Name, instructor.Id, instructor.FullName));
        }

        public async Task<Result> RemoveMeetingAsync(int sectionId, int meetingId, CancellationToken ct = default)
        {
            var meeting = await db.SectionMeetings.FirstOrDefaultAsync(m => m.Id == meetingId && m.SectionId == sectionId, ct);
            if (meeting == null)
                return Result.NotFound("Meeting not found.");

            db.SectionMeetings.Remove(meeting);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Timetables
        public async Task<IReadOnlyList<TimetableEntryDto>> GetInstructorTimetableAsync(int instructorId, int semesterId, CancellationToken ct = default) =>
            await Timetable(db.SectionMeetings.Where(m => m.InstructorId == instructorId && m.Section!.SemesterId == semesterId)).ToListAsync(ct);

        public async Task<IReadOnlyList<TimetableEntryDto>> GetStudentTimetableAsync(int studentId, int semesterId, CancellationToken ct = default)
        {
            var sectionIds = db.Enrollments
                .Where(e => e.StudentId == studentId && e.Section!.SemesterId == semesterId &&
                            (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval || e.Status == EnrollmentStatus.Completed))
                .Select(e => e.SectionId);
            return await Timetable(db.SectionMeetings.Where(m => sectionIds.Contains(m.SectionId))).ToListAsync(ct);
        }

        private static IQueryable<TimetableEntryDto> Timetable(IQueryable<SectionMeeting> meetings) =>
            meetings.AsNoTracking()
                .OrderBy(m => m.Day).ThenBy(m => m.StartTime)
                .Select(m => new TimetableEntryDto(m.SectionId, m.Section!.Course!.Code, m.Section.Course.Title, m.Section.Code,
                    m.Type, m.Day, m.StartTime, m.EndTime, m.Room!.Name, m.Instructor!.FullName));
        #endregion
    }
}
