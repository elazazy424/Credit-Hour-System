using ClosedXML.Excel;
using CHS.BLL.Dtos;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace CHS.BLL.Services
{
    /// <summary>
    /// Bulk import of students and courses from CSV or Excel (.xlsx). The first row holds the column names.
    /// Rows are matched on StudentNumber / Code: existing records are updated, new ones created.
    /// The import is all-or-nothing: if any row is invalid nothing is saved and every error is returned.
    /// </summary>
    public interface IImportService
    {
        Task<ImportResult> ImportStudentsAsync(Stream file, string fileName, bool dryRun, CancellationToken ct = default);
        Task<ImportResult> ImportCoursesAsync(Stream file, string fileName, bool dryRun, CancellationToken ct = default);
    }

    public sealed class ImportService : IImportService
    {
        public const int MaxRows = 10_000;

        public static readonly string[] StudentColumns =
            { "StudentNumber", "FullName", "Email", "NationalId", "DateOfBirth", "Phone", "ProgramCode", "AdvisorEmail", "AdmissionYear", "Status" };

        public static readonly string[] CourseColumns = { "Code", "Title", "Description", "CreditHours", "DepartmentCode", "IsActive", "HasPracticalExam" };

        private readonly AppDbContext db;
        private readonly IOutbox outbox;

        public ImportService(AppDbContext db, IOutbox outbox)
        {
            this.db = db;
            this.outbox = outbox;
        }

        public async Task<ImportResult> ImportStudentsAsync(Stream file, string fileName, bool dryRun, CancellationToken ct = default)
        {
            var (rows, parseError) = ReadRows(file, fileName, StudentColumns[..3]);
            if (parseError != null)
                return Failed(parseError);

            var programs = await db.Programs.ToDictionaryAsync(p => p.Code, p => p.Id, StringComparer.OrdinalIgnoreCase, ct);
            var advisors = await db.Instructors.ToDictionaryAsync(i => i.Email, i => i.Id, StringComparer.OrdinalIgnoreCase, ct);
            var numbers = rows.Select(r => r.Get("StudentNumber")).ToList();
            var existing = await db.Students.Where(s => numbers.Contains(s.StudentNumber)).ToDictionaryAsync(s => s.StudentNumber, StringComparer.OrdinalIgnoreCase, ct);
            var emailsInUse = await db.Students.Select(s => new { s.Email, s.StudentNumber }).ToListAsync(ct);
            var emailOwner = emailsInUse.ToDictionary(e => e.Email, e => e.StudentNumber, StringComparer.OrdinalIgnoreCase);

            var errors = new List<ImportRowError>();
            var seenNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int created = 0, updated = 0;

            foreach (var row in rows)
            {
                var rowErrors = new List<string>();
                var request = new StudentRequest
                {
                    StudentNumber = row.Get("StudentNumber"),
                    FullName = row.Get("FullName"),
                    Email = row.Get("Email"),
                    NationalId = row.GetOrNull("NationalId"),
                    Phone = row.GetOrNull("Phone"),
                };

                if (row.GetOrNull("DateOfBirth") is string dob)
                {
                    if (TryParseDate(dob, out var date)) request.DateOfBirth = date;
                    else rowErrors.Add($"DateOfBirth '{dob}' is not a date (use yyyy-MM-dd).");
                }

                if (programs.TryGetValue(row.Get("ProgramCode"), out var programId)) request.ProgramId = programId;
                else rowErrors.Add($"Unknown ProgramCode '{row.Get("ProgramCode")}'.");

                if (row.GetOrNull("AdvisorEmail") is string advisorEmail)
                {
                    if (advisors.TryGetValue(advisorEmail, out var advisorId)) request.AdvisorId = advisorId;
                    else rowErrors.Add($"No instructor with email '{advisorEmail}'.");
                }

                if (int.TryParse(row.Get("AdmissionYear"), out var year)) request.AdmissionYear = year;
                else rowErrors.Add("AdmissionYear must be a year.");

                if (row.GetOrNull("Status") is string status)
                {
                    if (Enum.TryParse<StudentStatus>(status, true, out var parsed) && Enum.IsDefined(parsed)) request.Status = parsed;
                    else rowErrors.Add($"Unknown Status '{status}'.");
                }

                rowErrors.AddRange(Validate(request));
                request.StudentNumber = request.StudentNumber.Trim();
                request.Email = request.Email.Trim();

                if (!seenNumbers.Add(request.StudentNumber))
                    rowErrors.Add($"StudentNumber {request.StudentNumber} appears more than once in the file.");
                if (!seenEmails.Add(request.Email))
                    rowErrors.Add($"Email {request.Email} appears more than once in the file.");
                if (emailOwner.TryGetValue(request.Email, out var owner) && !string.Equals(owner, request.StudentNumber, StringComparison.OrdinalIgnoreCase))
                    rowErrors.Add($"Email {request.Email} belongs to student {owner}.");

                if (rowErrors.Count > 0)
                {
                    errors.AddRange(rowErrors.Select(m => new ImportRowError(row.Number, m)));
                    continue;
                }

                if (!existing.TryGetValue(request.StudentNumber, out var student))
                {
                    student = new Student { StudentNumber = request.StudentNumber };
                    db.Students.Add(student);
                    created++;
                }
                else
                {
                    updated++;
                }

                student.FullName = request.FullName.Trim();
                student.Email = request.Email;
                student.NationalId = request.NationalId;
                student.DateOfBirth = request.DateOfBirth;
                student.Phone = request.Phone;
                student.ProgramId = request.ProgramId;
                student.AdvisorId = request.AdvisorId;
                student.AdmissionYear = request.AdmissionYear;
                student.Status = request.Status;
            }

            return await FinishAsync(created, updated, errors, dryRun, "students", ct);
        }

        public async Task<ImportResult> ImportCoursesAsync(Stream file, string fileName, bool dryRun, CancellationToken ct = default)
        {
            var (rows, parseError) = ReadRows(file, fileName, new[] { "Code", "Title", "CreditHours", "DepartmentCode" });
            if (parseError != null)
                return Failed(parseError);

            var departments = await db.Departments.ToDictionaryAsync(d => d.Code, d => d.Id, StringComparer.OrdinalIgnoreCase, ct);
            var codes = rows.Select(r => r.Get("Code").ToUpperInvariant()).ToList();
            var existing = await db.Courses.Where(c => codes.Contains(c.Code)).ToDictionaryAsync(c => c.Code, StringComparer.OrdinalIgnoreCase, ct);
            var publishedCourseIds = await db.Sections.Where(s => s.GradeStatus == GradeStatus.Published).Select(s => s.CourseId).Distinct().ToListAsync(ct);

            var errors = new List<ImportRowError>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int created = 0, updated = 0;

            foreach (var row in rows)
            {
                var rowErrors = new List<string>();
                var request = new CourseRequest
                {
                    Code = row.Get("Code").ToUpperInvariant(),
                    Title = row.Get("Title"),
                    Description = row.GetOrNull("Description"),
                };

                if (int.TryParse(row.Get("CreditHours"), out var hours)) request.CreditHours = hours;
                else rowErrors.Add("CreditHours must be a whole number.");

                if (departments.TryGetValue(row.Get("DepartmentCode"), out var departmentId)) request.DepartmentId = departmentId;
                else rowErrors.Add($"Unknown DepartmentCode '{row.Get("DepartmentCode")}'.");

                if (row.GetOrNull("IsActive") is string active)
                {
                    if (bool.TryParse(active, out var isActive)) request.IsActive = isActive;
                    else rowErrors.Add("IsActive must be true or false.");
                }

                if (row.GetOrNull("HasPracticalExam") is string practical)
                {
                    if (bool.TryParse(practical, out var hasPractical)) request.HasPracticalExam = hasPractical;
                    else rowErrors.Add("HasPracticalExam must be true or false.");
                }

                rowErrors.AddRange(Validate(request));
                if (!seen.Add(request.Code))
                    rowErrors.Add($"Code {request.Code} appears more than once in the file.");

                existing.TryGetValue(request.Code, out var course);
                if (course != null && course.CreditHours != request.CreditHours && publishedCourseIds.Contains(course.Id))
                    rowErrors.Add($"{request.Code} has published grades; its credit hours cannot change.");

                if (rowErrors.Count > 0)
                {
                    errors.AddRange(rowErrors.Select(m => new ImportRowError(row.Number, m)));
                    continue;
                }

                if (course == null)
                {
                    course = new Course { Code = request.Code };
                    db.Courses.Add(course);
                    created++;
                }
                else
                {
                    updated++;
                }

                course.Title = request.Title.Trim();
                course.Description = request.Description;
                course.CreditHours = request.CreditHours;
                course.DepartmentId = request.DepartmentId;
                course.IsActive = request.IsActive;
                course.HasPracticalExam = request.HasPracticalExam;
            }

            return await FinishAsync(created, updated, errors, dryRun, "courses", ct);
        }

        private async Task<ImportResult> FinishAsync(int created, int updated, List<ImportRowError> errors, bool dryRun, string what, CancellationToken ct)
        {
            if (errors.Count > 0 || dryRun)
            {
                db.ChangeTracker.Clear();
                return new ImportResult(errors.Count > 0 ? 0 : created, errors.Count > 0 ? 0 : updated,
                    errors.Select(e => e.Row).Distinct().Count(), errors);
            }

            outbox.Add($"import.{what}", new { Created = created, Updated = updated });
            await db.SaveChangesAsync(ct);
            return new ImportResult(created, updated, 0, errors);
        }

        private static ImportResult Failed(string message) => new(0, 0, 0, new[] { new ImportRowError(0, message) });

        private static IEnumerable<string> Validate(object request)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
            return results.Select(r => r.ErrorMessage ?? "Invalid value.");
        }

        private static bool TryParseDate(string value, out DateOnly date) =>
            DateOnly.TryParseExact(value, new[] { "yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ||
            DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

        #region File reading
        private sealed class Row
        {
            private readonly Dictionary<string, string> values;
            public Row(int number, Dictionary<string, string> values) { Number = number; this.values = values; }
            public int Number { get; }
            public string Get(string column) => values.TryGetValue(column, out var v) ? v : string.Empty;
            public string? GetOrNull(string column) => string.IsNullOrWhiteSpace(Get(column)) ? null : Get(column);
        }

        private static (List<Row> Rows, string? Error) ReadRows(Stream file, string fileName, IReadOnlyCollection<string> requiredColumns)
        {
            List<string> headers;
            List<(int Number, List<string> Cells)> data;
            try
            {
                var extension = Path.GetExtension(fileName).ToLowerInvariant();
                (headers, data) = extension switch
                {
                    ".csv" => ReadCsv(file),
                    ".xlsx" => ReadExcel(file),
                    _ => throw new InvalidDataException("Upload a .csv or .xlsx file.")
                };
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or FormatException or ArgumentException)
            {
                return (new(), $"The file could not be read: {ex.Message}");
            }

            var missing = requiredColumns.Where(c => !headers.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
            if (missing.Count > 0)
                return (new(), $"Missing columns: {string.Join(", ", missing)}.");
            if (data.Count == 0)
                return (new(), "The file has no data rows.");
            if (data.Count > MaxRows)
                return (new(), $"The file has {data.Count} rows; the limit is {MaxRows}.");

            var rows = data.Select(d =>
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < headers.Count && i < d.Cells.Count; i++)
                    values[headers[i]] = d.Cells[i].Trim();
                return new Row(d.Number, values);
            }).ToList();
            return (rows, null);
        }

        private static (List<string>, List<(int, List<string>)>) ReadCsv(Stream file)
        {
            using var reader = new StreamReader(file, leaveOpen: true);
            var records = ParseCsv(reader.ReadToEnd()).ToList();
            if (records.Count == 0)
                return (new(), new());

            var headers = records[0].Cells.Select(h => h.Trim().TrimStart('\uFEFF')).ToList();
            var rows = records.Skip(1).Where(r => !r.Cells.All(string.IsNullOrWhiteSpace)).Take(MaxRows + 1).ToList();
            return (headers, rows);
        }

        /// <summary>
        /// RFC 4180 CSV: quoted fields may contain the delimiter, quotes ("") and line breaks.
        /// The delimiter (comma or semicolon, as Excel uses in some locales) is taken from the header line.
        /// </summary>
        internal static IEnumerable<(int Line, List<string> Cells)> ParseCsv(string text)
        {
            var firstLine = text.Split('\n', 2)[0];
            var delimiter = firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',') ? ';' : ',';

            var cells = new List<string>();
            var cell = new System.Text.StringBuilder();
            var inQuotes = false;
            var line = 1;
            var recordLine = 1;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (inQuotes)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else if (c == '"') inQuotes = false;
                    else { if (c == '\n') line++; cell.Append(c); }
                    continue;
                }

                if (c == '"') inQuotes = true;
                else if (c == delimiter) { cells.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\r') { }
                else if (c == '\n')
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                    yield return (recordLine, cells);
                    cells = new List<string>();
                    line++;
                    recordLine = line;
                }
                else cell.Append(c);
            }

            if (inQuotes)
                throw new InvalidDataException($"Unclosed quote in the record starting on line {recordLine}.");
            if (cell.Length > 0 || cells.Count > 0)
            {
                cells.Add(cell.ToString());
                yield return (recordLine, cells);
            }
        }

        private static (List<string>, List<(int, List<string>)>) ReadExcel(Stream file)
        {
            using var workbook = new XLWorkbook(file);
            var sheet = workbook.Worksheets.First();
            var used = sheet.RangeUsed();
            if (used == null)
                return (new(), new());

            var columnCount = used.ColumnCount();
            var headerRow = used.FirstRow();
            var headers = Enumerable.Range(1, columnCount).Select(i => headerRow.Cell(i).GetString().Trim()).ToList();
            var rows = new List<(int, List<string>)>();
            foreach (var row in used.RowsUsed().Skip(1))
            {
                var cells = Enumerable.Range(1, columnCount).Select(i =>
                {
                    var cell = row.Cell(i);
                    return cell.DataType == XLDataType.DateTime ? cell.GetDateTime().ToString("yyyy-MM-dd") : cell.GetFormattedString();
                }).ToList();
                if (cells.All(string.IsNullOrWhiteSpace))
                    continue;
                rows.Add((row.RowNumber(), cells));
                if (rows.Count > MaxRows)
                    break;
            }
            return (headers, rows);
        }
        #endregion
    }
}
