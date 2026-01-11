using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dersprogramolusturucu.Migrations
{
    /// <inheritdoc />
    public partial class RestrictDelete_ProgramKaydi_Derslik : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProgramKayitlari_Derslikler_DerslikId",
                table: "ProgramKayitlari");

            migrationBuilder.AddForeignKey(
                name: "FK_ProgramKayitlari_Derslikler_DerslikId",
                table: "ProgramKayitlari",
                column: "DerslikId",
                principalTable: "Derslikler",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProgramKayitlari_Derslikler_DerslikId",
                table: "ProgramKayitlari");

            migrationBuilder.AddForeignKey(
                name: "FK_ProgramKayitlari_Derslikler_DerslikId",
                table: "ProgramKayitlari",
                column: "DerslikId",
                principalTable: "Derslikler",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
