using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pythagore.Module.Assessment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MockExam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "RoomId",
                schema: "assessment",
                table: "Attempts",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "assessment",
                table: "Attempts",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "QuestionSet",
                schema: "assessment",
                table: "Attempts",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "ExamQuestionId",
                schema: "assessment",
                table: "Answers",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<int>(
                name: "QuestionIndex",
                schema: "assessment",
                table: "Answers",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Answers_AttemptId_QuestionIndex",
                schema: "assessment",
                table: "Answers",
                columns: new[] { "AttemptId", "QuestionIndex" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Answers_AttemptId_QuestionIndex",
                schema: "assessment",
                table: "Answers");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "assessment",
                table: "Attempts");

            migrationBuilder.DropColumn(
                name: "QuestionSet",
                schema: "assessment",
                table: "Attempts");

            migrationBuilder.DropColumn(
                name: "QuestionIndex",
                schema: "assessment",
                table: "Answers");

            migrationBuilder.AlterColumn<int>(
                name: "RoomId",
                schema: "assessment",
                table: "Attempts",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "ExamQuestionId",
                schema: "assessment",
                table: "Answers",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
