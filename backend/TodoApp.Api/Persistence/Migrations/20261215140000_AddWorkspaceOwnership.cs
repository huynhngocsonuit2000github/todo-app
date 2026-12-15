using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TodoApp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkspaceOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Categories_Name",
                table: "Categories");

            migrationBuilder.DropIndex(
                name: "IX_Tags_Name",
                table: "Tags");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "Categories",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "Tags",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "Todos",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            var designatedOwnerId = LegacyMigrationScope.CurrentOwnerUserId;
            if (!string.IsNullOrWhiteSpace(designatedOwnerId))
            {
                var escapedOwnerId = designatedOwnerId.Replace("'", "''", StringComparison.Ordinal);
                migrationBuilder.Sql($"""
                    UPDATE Categories
                    SET UserId = '{escapedOwnerId}'
                    WHERE UserId = ''
                      AND EXISTS (SELECT 1 FROM AspNetUsers WHERE Id = '{escapedOwnerId}');

                    UPDATE Tags
                    SET UserId = '{escapedOwnerId}'
                    WHERE UserId = ''
                      AND EXISTS (SELECT 1 FROM AspNetUsers WHERE Id = '{escapedOwnerId}');

                    UPDATE Todos
                    SET UserId = '{escapedOwnerId}'
                    WHERE UserId = ''
                      AND EXISTS (SELECT 1 FROM AspNetUsers WHERE Id = '{escapedOwnerId}');
                    """);
            }

            // Fail closed if any legacy workspace rows exist without an explicitly designated verified owner.
            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS temp.__legacy_owner_guard;
                CREATE TEMP TABLE __legacy_owner_guard (
                    ok INTEGER NOT NULL CHECK (ok = 1)
                );
                INSERT INTO __legacy_owner_guard (ok)
                SELECT CASE
                    WHEN EXISTS (SELECT 1 FROM Categories WHERE UserId = '' OR UserId NOT IN (SELECT Id FROM AspNetUsers))
                      OR EXISTS (SELECT 1 FROM Tags WHERE UserId = '' OR UserId NOT IN (SELECT Id FROM AspNetUsers))
                      OR EXISTS (SELECT 1 FROM Todos WHERE UserId = '' OR UserId NOT IN (SELECT Id FROM AspNetUsers))
                    THEN 0
                    ELSE 1
                END;
                DROP TABLE temp.__legacy_owner_guard;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_UserId",
                table: "Categories",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_UserId_Name",
                table: "Categories",
                columns: new[] { "UserId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tags_UserId",
                table: "Tags",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Tags_UserId_Name",
                table: "Tags",
                columns: new[] { "UserId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Todos_UserId",
                table: "Todos",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Categories_AspNetUsers_UserId",
                table: "Categories",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Tags_AspNetUsers_UserId",
                table: "Tags",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Todos_AspNetUsers_UserId",
                table: "Todos",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Categories_AspNetUsers_UserId",
                table: "Categories");

            migrationBuilder.DropForeignKey(
                name: "FK_Tags_AspNetUsers_UserId",
                table: "Tags");

            migrationBuilder.DropForeignKey(
                name: "FK_Todos_AspNetUsers_UserId",
                table: "Todos");

            migrationBuilder.DropIndex(
                name: "IX_Categories_UserId",
                table: "Categories");

            migrationBuilder.DropIndex(
                name: "IX_Categories_UserId_Name",
                table: "Categories");

            migrationBuilder.DropIndex(
                name: "IX_Tags_UserId",
                table: "Tags");

            migrationBuilder.DropIndex(
                name: "IX_Tags_UserId_Name",
                table: "Tags");

            migrationBuilder.DropIndex(
                name: "IX_Todos_UserId",
                table: "Todos");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Tags");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Todos");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_Name",
                table: "Categories",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tags_Name",
                table: "Tags",
                column: "Name",
                unique: true);
        }
    }
}
