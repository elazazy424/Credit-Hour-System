using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CHS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class BylawRequirements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAuditor",
                table: "Students",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ProgramChanges",
                table: "Students",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SecondaryTrack",
                table: "Students",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Mathematics");

            migrationBuilder.AddColumn<bool>(
                name: "NotRegistered",
                table: "SemesterRecords",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryMode",
                table: "Sections",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "FaceToFace");

            migrationBuilder.AddColumn<int>(
                name: "FaceToFacePercent",
                table: "Sections",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FinalExamAt",
                table: "Sections",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FinalExamOnline",
                table: "Sections",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "Sections",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "MinimumEnrollment",
                table: "Sections",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ScienceTrackMathCourseId",
                table: "Programs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "IncompleteDeadline",
                table: "Enrollments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MissedFinalExcused",
                table: "Enrollments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsPassFail",
                table: "Courses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "MinimumEarnedHours",
                table: "Courses",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MinimumLoadExceptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    SemesterId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MinimumLoadExceptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MinimumLoadExceptions_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MinimumLoadExceptions_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NonRegistrationWarnings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    SemesterId = table.Column<int>(type: "int", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IssuedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NonRegistrationWarnings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NonRegistrationWarnings_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NonRegistrationWarnings_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TransferCredits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    CourseId = table.Column<int>(type: "int", nullable: false),
                    Institution = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    OriginalCourse = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Mark = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Letter = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransferCredits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TransferCredits_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TransferCredits_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Programs_ScienceTrackMathCourseId",
                table: "Programs",
                column: "ScienceTrackMathCourseId");

            migrationBuilder.CreateIndex(
                name: "IX_MinimumLoadExceptions_SemesterId",
                table: "MinimumLoadExceptions",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_MinimumLoadExceptions_StudentId_SemesterId",
                table: "MinimumLoadExceptions",
                columns: new[] { "StudentId", "SemesterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NonRegistrationWarnings_SemesterId",
                table: "NonRegistrationWarnings",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_NonRegistrationWarnings_StudentId_SemesterId",
                table: "NonRegistrationWarnings",
                columns: new[] { "StudentId", "SemesterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TransferCredits_CourseId",
                table: "TransferCredits",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferCredits_StudentId_CourseId",
                table: "TransferCredits",
                columns: new[] { "StudentId", "CourseId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Programs_Courses_ScienceTrackMathCourseId",
                table: "Programs",
                column: "ScienceTrackMathCourseId",
                principalTable: "Courses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Programs_Courses_ScienceTrackMathCourseId",
                table: "Programs");

            migrationBuilder.DropTable(
                name: "MinimumLoadExceptions");

            migrationBuilder.DropTable(
                name: "NonRegistrationWarnings");

            migrationBuilder.DropTable(
                name: "TransferCredits");

            migrationBuilder.DropIndex(
                name: "IX_Programs_ScienceTrackMathCourseId",
                table: "Programs");

            migrationBuilder.DropColumn(
                name: "IsAuditor",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "ProgramChanges",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "SecondaryTrack",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "NotRegistered",
                table: "SemesterRecords");

            migrationBuilder.DropColumn(
                name: "DeliveryMode",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "FaceToFacePercent",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "FinalExamAt",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "FinalExamOnline",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "MinimumEnrollment",
                table: "Sections");

            migrationBuilder.DropColumn(
                name: "ScienceTrackMathCourseId",
                table: "Programs");

            migrationBuilder.DropColumn(
                name: "IncompleteDeadline",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "MissedFinalExcused",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "IsPassFail",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "MinimumEarnedHours",
                table: "Courses");
        }
    }
}
