using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fiszki.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddUserOpenRouterKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OpenRouterKeyEncrypted",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OpenRouterKeyLastFour",
                table: "users",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OpenRouterKeyEncrypted",
                table: "users");

            migrationBuilder.DropColumn(
                name: "OpenRouterKeyLastFour",
                table: "users");
        }
    }
}
