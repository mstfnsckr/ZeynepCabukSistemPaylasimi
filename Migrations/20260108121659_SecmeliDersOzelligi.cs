using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dersprogramolusturucu.Migrations
{
    /// <inheritdoc />
    public partial class SecmeliDersOzelligi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Secmeli",
                table: "Dersler",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Secmeli",
                table: "Dersler");
        }
    }
}
