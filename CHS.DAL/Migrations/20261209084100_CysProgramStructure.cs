using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CHS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CysProgramStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FromSemesterSystem",
                table: "TransferCredits",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RecommendedSemester",
                table: "StudyPlanCourses",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequirementGroupId",
                table: "StudyPlanCourses",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FailedAtPreviousInstitution",
                table: "Students",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "Students",
                type: "int",
                nullable: false,
                defaultValue: 1);

            // Bylaw art. 28: existing students start at the level of the hours they have passed.
            migrationBuilder.Sql("UPDATE Students SET Level = CASE WHEN EarnedCreditHours >= 102 THEN 4 WHEN EarnedCreditHours >= 66 THEN 3 WHEN EarnedCreditHours >= 32 THEN 2 ELSE 1 END;");

            migrationBuilder.AddColumn<int>(
                name: "ContinuesCourseId",
                table: "Courses",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsHumanities",
                table: "Courses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "RequirementGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProgramId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RequiredHours = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequirementGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequirementGroups_Programs_ProgramId",
                        column: x => x.ProgramId,
                        principalTable: "Programs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudyPlanCourses_RequirementGroupId",
                table: "StudyPlanCourses",
                column: "RequirementGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_ContinuesCourseId",
                table: "Courses",
                column: "ContinuesCourseId");

            migrationBuilder.CreateIndex(
                name: "IX_RequirementGroups_ProgramId_Name",
                table: "RequirementGroups",
                columns: new[] { "ProgramId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Courses_Courses_ContinuesCourseId",
                table: "Courses",
                column: "ContinuesCourseId",
                principalTable: "Courses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StudyPlanCourses_RequirementGroups_RequirementGroupId",
                table: "StudyPlanCourses",
                column: "RequirementGroupId",
                principalTable: "RequirementGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Courses_Courses_ContinuesCourseId",
                table: "Courses");

            migrationBuilder.DropForeignKey(
                name: "FK_StudyPlanCourses_RequirementGroups_RequirementGroupId",
                table: "StudyPlanCourses");

            migrationBuilder.DropTable(
                name: "RequirementGroups");

            migrationBuilder.DropIndex(
                name: "IX_StudyPlanCourses_RequirementGroupId",
                table: "StudyPlanCourses");

            migrationBuilder.DropIndex(
                name: "IX_Courses_ContinuesCourseId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "FromSemesterSystem",
                table: "TransferCredits");

            migrationBuilder.DropColumn(
                name: "RecommendedSemester",
                table: "StudyPlanCourses");

            migrationBuilder.DropColumn(
                name: "RequirementGroupId",
                table: "StudyPlanCourses");

            migrationBuilder.DropColumn(
                name: "FailedAtPreviousInstitution",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "ContinuesCourseId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "IsHumanities",
                table: "Courses");
        }
    }
}
