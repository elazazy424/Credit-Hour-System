using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Services;
using CHS.DAL.Entities;
using System.Text;

namespace CHS.Tests
{
    public class CatalogSchedulingTests : IDisposable
    {
        private readonly TestUniversity u = new();
        public void Dispose() => u.Dispose();

        [Fact]
        public async Task RequisiteCycle_IsRejected()
        {
            // MTH102 already requires MTH101; making MTH101 require MTH102 would be a loop.
            var result = await u.Service<ICatalogService>().AddRequisiteAsync(u.Math1, new RequisiteRequest { RequiredCourseId = u.Math2 });
            Assert.False(result.Succeeded);
        }

        [Fact]
        public async Task DuplicateCourseCode_IsConflict()
        {
            var result = await u.Service<ICatalogService>().CreateCourseAsync(new CourseRequest
            {
                Code = "mth101", Title = "Duplicate", CreditHours = 3, DepartmentId = u.DepartmentId
            });
            Assert.Equal(ResultStatus.Conflict, result.Status);
        }

        private Task<Result<MeetingDto>> AddMeeting(int section, int instructor, int room, int hour = 8) =>
            u.Service<ISchedulingService>().AddMeetingAsync(section, new MeetingRequest
            {
                Day = DayOfWeek.Sunday, StartTime = new TimeOnly(hour, 0), EndTime = new TimeOnly(hour + 2, 0), RoomId = room, InstructorId = instructor
            });

        private async Task<int> EmptySectionAsync(int course, int capacity = 30)
        {
            var created = await u.Service<ISchedulingService>().CreateSectionAsync(new SectionRequest
            {
                CourseId = course, SemesterId = u.FallId, Code = "X" + course, Capacity = capacity
            });
            return created.Value!.Id;
        }

        [Fact]
        public async Task InstructorDoubleBooking_IsRejected()
        {
            u.AddSection(u.Math1, u.FallId, hour: 8, instructorId: u.OtherInstructorId);
            var section = await EmptySectionAsync(u.Physics);

            var result = await AddMeeting(section, u.OtherInstructorId, u.SmallRoomId, hour: 9);
            Assert.False(result.Succeeded);
        }

        [Fact]
        public async Task RoomDoubleBooking_IsRejected()
        {
            u.AddSection(u.Math1, u.FallId, hour: 8);
            var section = await EmptySectionAsync(u.Physics);

            Assert.False((await AddMeeting(section, u.OtherInstructorId, u.HallId, hour: 8)).Succeeded);
            Assert.True((await AddMeeting(section, u.OtherInstructorId, u.HallId, hour: 10)).Succeeded);
        }

        [Fact]
        public async Task RoomTooSmall_IsRejected()
        {
            var section = await EmptySectionAsync(u.Physics, capacity: 40);
            Assert.False((await AddMeeting(section, u.OtherInstructorId, u.SmallRoomId)).Succeeded);
        }

        [Fact]
        public async Task SemesterDates_MustBeInOrder()
        {
            var request = new SemesterRequest
            {
                Name = "Bad", Term = Term.Spring, Year = 2027,
                StartDate = new(2027, 2, 1), EndDate = new(2027, 1, 1),
                RegistrationStart = new(2027, 1, 1), RegistrationEnd = new(2027, 1, 10),
                AddDropDeadline = new(2027, 2, 7), WithdrawDeadline = new(2027, 3, 1)
            };
            var errors = request.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(request)).ToList();
            Assert.NotEmpty(errors);
        }
    }

    public class ImportAndDocumentTests : IDisposable
    {
        private readonly TestUniversity u = new();
        public void Dispose() => u.Dispose();

        private static MemoryStream Csv(string text) => new(Encoding.UTF8.GetBytes(text));

        [Fact]
        public void CsvParser_HandlesQuotesAndSemicolons()
        {
            var rows = ImportService.ParseCsv("A;B\n\"x;1\";\"say \"\"hi\"\"\"\r\n\"multi\nline\";2").ToList();
            Assert.Equal(3, rows.Count);
            Assert.Equal(new[] { "x;1", "say \"hi\"" }, rows[1].Cells);
            Assert.Equal("multi\nline", rows[2].Cells[0]);
        }

        [Fact]
        public async Task ImportStudents_CreatesAndUpdates()
        {
            u.AddStudent("EXIST1");
            var csv = "StudentNumber,FullName,Email,ProgramCode,AdvisorEmail,AdmissionYear,DateOfBirth\n" +
                      "NEW001,New Student,new001@u.edu,CS,advisor@u.edu,2026,2005-03-01\n" +
                      "EXIST1,Renamed Student,EXIST1@u.edu,CS,,2025,\n";

            var result = await u.Service<IImportService>().ImportStudentsAsync(Csv(csv), "students.csv", dryRun: false);

            Assert.Empty(result.Errors);
            Assert.Equal((1, 1), (result.Created, result.Updated));
            using var db = u.NewContext();
            Assert.Equal("Renamed Student", db.Students.Single(s => s.StudentNumber == "EXIST1").FullName);
            Assert.Equal(u.AdvisorId, db.Students.Single(s => s.StudentNumber == "NEW001").AdvisorId);
        }

        [Fact]
        public async Task ImportStudents_AnyBadRow_SavesNothing()
        {
            var csv = "StudentNumber,FullName,Email,ProgramCode,AdmissionYear\n" +
                      "OK0001,Good Row,ok@u.edu,CS,2026\n" +
                      "BAD001,Bad Row,not-an-email,NOPE,year\n";

            var result = await u.Service<IImportService>().ImportStudentsAsync(Csv(csv), "students.csv", dryRun: false);

            Assert.Equal(1, result.Failed);
            Assert.All(result.Errors, e => Assert.Equal(3, e.Row));
            using var db = u.NewContext();
            Assert.False(db.Students.Any(s => s.StudentNumber == "OK0001"));
        }

        [Fact]
        public async Task ImportCourses_FromExcel()
        {
            using var workbook = new ClosedXML.Excel.XLWorkbook();
            var sheet = workbook.AddWorksheet("Courses");
            sheet.Cell(1, 1).Value = "Code"; sheet.Cell(1, 2).Value = "Title"; sheet.Cell(1, 3).Value = "CreditHours"; sheet.Cell(1, 4).Value = "DepartmentCode";
            sheet.Cell(2, 1).Value = "cse301"; sheet.Cell(2, 2).Value = "Compilers"; sheet.Cell(2, 3).Value = 3; sheet.Cell(2, 4).Value = "CSE";
            var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            var result = await u.Service<IImportService>().ImportCoursesAsync(stream, "courses.xlsx", dryRun: false);

            Assert.Empty(result.Errors);
            using var db = u.NewContext();
            Assert.Equal("Compilers", db.Courses.Single(c => c.Code == "CSE301").Title);
        }

        [Fact]
        public async Task DryRun_DoesNotSave()
        {
            var csv = "Code,Title,CreditHours,DepartmentCode\nCSE999,Dry,3,CSE\n";
            var result = await u.Service<IImportService>().ImportCoursesAsync(Csv(csv), "c.csv", dryRun: true);

            Assert.Equal(1, result.Created);
            using var db = u.NewContext();
            Assert.False(db.Courses.Any(c => c.Code == "CSE999"));
        }

        [Fact]
        public async Task TranscriptAndCertificate_ArePdf()
        {
            var student = u.AddStudent("S1");
            u.AddCompleted(student, u.Math1, LetterGrade.A, 3.7m);
            await u.Service<IRegistrationService>().EnrollAsync(student, new EnrollRequest { SectionId = u.AddSection(u.Prog1, u.FallId) });

            var documents = u.Service<IDocumentService>();
            var transcript = await documents.TranscriptPdfAsync(student);
            var certificate = await documents.EnrollmentCertificatePdfAsync(student, u.FallId);

            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(transcript.Value!, 0, 4));
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(certificate.Value!, 0, 4));
        }
    }
}
