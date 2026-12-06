using CHS.BLL.Policies;
using CHS.BLL.Common;
using CHS.BLL.Dtos;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CHS.BLL.Services
{
    /// <summary>Official documents generated as PDF.</summary>
    public interface IDocumentService
    {
        Task<Result<byte[]>> TranscriptPdfAsync(int studentId, CancellationToken ct = default);
        Task<Result<byte[]>> EnrollmentCertificatePdfAsync(int studentId, int semesterId, CancellationToken ct = default);
    }

    public sealed class DocumentService : IDocumentService
    {
        private readonly IAcademicRecordService records;
        private readonly IRegistrationService registration;
        private readonly TimeProvider clock;
        private readonly AcademicOptions options;

        static DocumentService()
        {
            // QuestPDF is free for organisations under the Community licence threshold; see https://www.questpdf.com/license/
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public DocumentService(IAcademicRecordService records, IRegistrationService registration, TimeProvider clock, IOptions<AcademicOptions> options)
        {
            this.records = records;
            this.registration = registration;
            this.clock = clock;
            this.options = options.Value;
        }

        public async Task<Result<byte[]>> TranscriptPdfAsync(int studentId, CancellationToken ct = default)
        {
            var result = await records.GetTranscriptAsync(studentId, ct);
            if (result.Value is not { } transcript)
                return Result<byte[]>.NotFound(result.Message ?? "Student not found.");

            var pdf = Document.Create(container => container.Page(page =>
            {
                Setup(page);
                page.Header().Element(h => Header(h, "Academic Transcript"));
                page.Content().PaddingVertical(10).Column(column =>
                {
                    column.Spacing(8);
                    column.Item().Text(t =>
                    {
                        t.Line($"Student: {transcript.StudentName}").SemiBold();
                        t.Line($"Student number: {transcript.StudentNumber}");
                        t.Line($"Program: {transcript.ProgramName}");
                    });

                    foreach (var semester in transcript.Semesters)
                    {
                        column.Item().PaddingTop(6).Text(semester.SemesterName).FontSize(12).SemiBold();
                        if (semester.NotRegistered)
                        {
                            column.Item().Text("Not registered: academic warning (art. 11).").Italic();
                            continue;
                        }
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(70);
                                c.RelativeColumn();
                                c.ConstantColumn(45);
                                c.ConstantColumn(45);
                                c.ConstantColumn(45);
                            });
                            table.Header(h =>
                            {
                                foreach (var title in new[] { "Code", "Course", "Hours", "Grade", "Points" })
                                    h.Cell().BorderBottom(1).PaddingBottom(2).Text(title).SemiBold();
                            });
                            foreach (var course in semester.Courses)
                            {
                                table.Cell().Text(course.CourseCode);
                                table.Cell().Text(course.CourseTitle + (course.IsRetake ? " (retake)" : "") + (course.CountsInGpa ? "" : " *"));
                                table.Cell().Text(course.CreditHours.ToString());
                                table.Cell().Text(course.Letter ?? "");
                                table.Cell().Text(course.GradePoints?.ToString("0.0") ?? "");
                            }
                        });
                        column.Item().AlignRight().Text(
                            $"Semester GPA {semester.SemesterGpa:0.00}   Cumulative GPA {semester.CumulativeGpa:0.00} ({RatingPolicy.Display(semester.Rating)})   Standing {semester.Standing}");
                    }

                    if (transcript.TransferCredits.Count > 0)
                    {
                        column.Item().PaddingTop(6).Text("Transferred courses").FontSize(12).SemiBold();
                        foreach (var transfer in transcript.TransferCredits)
                            column.Item().Text($"{transfer.CourseCode}  {transfer.CourseTitle}  {transfer.CreditHours} h  {transfer.Letter}  (from {transfer.OriginalCourse}, {transfer.Institution})");
                    }

                    column.Item().PaddingTop(10).BorderTop(1).PaddingTop(6).Text(t =>
                    {
                        t.Line($"Cumulative GPA: {transcript.CumulativeGpa:0.00} - rating: {RatingPolicy.Display(transcript.Rating)}").SemiBold();
                        t.Line($"Earned credit hours: {transcript.EarnedCreditHours}");
                        t.Line($"Academic standing: {transcript.Standing}");
                        t.Line("* Not counted in the cumulative GPA (replaced by a better attempt, W, I, or a pass/fail course).").FontSize(8);
                    });
                });
                page.Footer().Element(Footer);
            })).GeneratePdf();

            return Result<byte[]>.Ok(pdf);
        }

        public async Task<Result<byte[]>> EnrollmentCertificatePdfAsync(int studentId, int semesterId, CancellationToken ct = default)
        {
            var transcript = await records.GetTranscriptAsync(studentId, ct);
            var summary = await registration.GetSummaryAsync(studentId, semesterId, ct);
            if (transcript.Value is not { } student || summary.Value is not { } registered)
                return Result<byte[]>.NotFound("Student or semester not found.");

            var courses = registered.Enrollments
                .Where(e => e.Status is DAL.Entities.EnrollmentStatus.Registered or DAL.Entities.EnrollmentStatus.Completed)
                .ToList();
            if (courses.Count == 0)
                return Result<byte[]>.Invalid($"The student is not enrolled in any course in {registered.SemesterName}.");

            var pdf = Document.Create(container => container.Page(page =>
            {
                Setup(page);
                page.Header().Element(h => Header(h, "Enrollment Certificate"));
                page.Content().PaddingVertical(20).Column(column =>
                {
                    column.Spacing(10);
                    column.Item().Text(
                        $"This is to certify that {student.StudentName} (student number {student.StudentNumber}), " +
                        $"enrolled in the {student.ProgramName} program, is registered for {courses.Sum(c => c.CreditHours)} credit hours " +
                        $"in the {registered.SemesterName} semester in the following courses:");
                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(70);
                            c.RelativeColumn();
                            c.ConstantColumn(50);
                        });
                        foreach (var course in courses)
                        {
                            table.Cell().Text(course.CourseCode);
                            table.Cell().Text(course.CourseTitle);
                            table.Cell().Text($"{course.CreditHours} h");
                        }
                    });
                    column.Item().PaddingTop(20).Text("This certificate is issued at the student's request.");
                });
                page.Footer().Element(Footer);
            })).GeneratePdf();

            return Result<byte[]>.Ok(pdf);
        }

        private static void Setup(PageDescriptor page)
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(x => x.FontSize(10));
        }

        private void Header(IContainer container, string title) =>
            container.BorderBottom(1).PaddingBottom(6).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(options.UniversityName).FontSize(16).Bold();
                    c.Item().Text(title).FontSize(13);
                });
                row.ConstantItem(160).AlignRight().Text($"Issued {options.Today(clock):yyyy-MM-dd}");
            });

        private static void Footer(IContainer container) =>
            container.AlignCenter().Text(t =>
            {
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
    }
}
