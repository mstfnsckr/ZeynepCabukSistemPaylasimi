using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dersprogramolusturucu.Migrations
{
    /// <inheritdoc />
    public partial class AddDersAktifFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Aktif",
                table: "Dersler",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Aktif",
                table: "Dersler");
        }
    }
}
