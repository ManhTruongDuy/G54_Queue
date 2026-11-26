using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Queue.Api.Migrations
{
    /// <inheritdoc />
    public partial class LobbyDeskConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Locked",
                table: "Desks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "Desks",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string[]>(
                name: "Services",
                table: "Desks",
                type: "text[]",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "Desks",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "Locked", "Revision", "Services" },
                values: new object[] { false, 0, null });

            migrationBuilder.UpdateData(
                table: "Desks",
                keyColumn: "Id",
                keyValue: 2,
                columns: new[] { "Locked", "Revision", "Services" },
                values: new object[] { false, 0, null });

            migrationBuilder.InsertData(
                table: "Desks",
                columns: new[] { "Id", "Employee", "Locked", "Position", "PriorityStreak", "Revision", "Services" },
                values: new object[,]
                {
                    { 3, null, true, "TELLER", 0, 0, null },
                    { 4, null, true, "SALES", 0, 0, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Desks",
                keyColumn: "Id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Desks",
                keyColumn: "Id",
                keyValue: 4);

            migrationBuilder.DropColumn(
                name: "Locked",
                table: "Desks");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Desks");

            migrationBuilder.DropColumn(
                name: "Services",
                table: "Desks");
        }
    }
}
