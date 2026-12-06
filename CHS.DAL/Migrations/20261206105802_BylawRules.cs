using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CHS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class BylawRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "PreFinal",
                table: "Enrollments",
                newName: "PracticalExam");

            migrationBuilder.AddColumn<int>(
                name: "FinalChanceFromSemesterId",
                table: "Students",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WarningCount",
                table: "Students",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "SemesterRecords",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "Warned",
                table: "SemesterRecords",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AbsenceExcused",
                table: "Enrollments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "GradeCap",
                table: "Enrollments",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasPracticalExam",
                table: "Courses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PrerequisiteWaivers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    CourseId = table.Column<int>(type: "int", nullable: false),
                    RequiredCourseId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    GrantedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrerequisiteWaivers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrerequisiteWaivers_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrerequisiteWaivers_Courses_RequiredCourseId",
                        column: x => x.RequiredCourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrerequisiteWaivers_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StudentSuspensions",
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
                    table.PrimaryKey("PK_StudentSuspensions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentSuspensions_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentSuspensions_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Students_FinalChanceFromSemesterId",
                table: "Students",
                column: "FinalChanceFromSemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_PrerequisiteWaivers_CourseId",
                table: "PrerequisiteWaivers",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_PrerequisiteWaivers_RequiredCourseId",
                table: "PrerequisiteWaivers",
                column: "RequiredCourseId");

            migrationBuilder.CreateIndex(
                name: "IX_PrerequisiteWaivers_StudentId_CourseId_RequiredCourseId",
                table: "PrerequisiteWaivers",
                columns: new[] { "StudentId", "CourseId", "RequiredCourseId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentSuspensions_SemesterId",
                table: "StudentSuspensions",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentSuspensions_StudentId_SemesterId",
                table: "StudentSuspensions",
                columns: new[] { "StudentId", "SemesterId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Students_Semesters_FinalChanceFromSemesterId",
                table: "Students",
                column: "FinalChanceFromSemesterId",
                principalTable: "Semesters",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Students_Semesters_FinalChanceFromSemesterId",
                table: "Students");

            migrationBuilder.DropTable(
                name: "PrerequisiteWaivers");

            migrationBuilder.DropTable(
                name: "StudentSuspensions");

            migrationBuilder.DropIndex(
                name: "IX_Students_FinalChanceFromSemesterId",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "FinalChanceFromSemesterId",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "WarningCount",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "SemesterRecords");

            migrationBuilder.DropColumn(
                name: "Warned",
                table: "SemesterRecords");

            migrationBuilder.DropColumn(
                name: "AbsenceExcused",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "GradeCap",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "HasPracticalExam",
                table: "Courses");

            migrationBuilder.RenameColumn(
                name: "PracticalExam",
                table: "Enrollments",
                newName: "PreFinal");
        }
    }
}
