using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TodoApp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTodoStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "Todos",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("UPDATE Todos SET Status = 2 WHERE IsCompleted = 1;");

            migrationBuilder.CreateIndex(
                name: "IX_Todos_Status",
                table: "Todos",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Todos_Status",
                table: "Todos");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Todos");
        }
    }
}
