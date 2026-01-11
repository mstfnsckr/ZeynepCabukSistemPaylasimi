using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dersprogramolusturucu.Migrations
{
    /// <inheritdoc />
    public partial class AddDerslikAktifFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Aktif",
                table: "Derslikler",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Aktif",
                table: "Derslikler");
        }
    }
}
