using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dersprogramolusturucu.Migrations
{
    /// <inheritdoc />
    public partial class AddAktifDonemAndTransferFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AsalFakulteId",
                table: "DersAcimlari",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TransferEdildi",
                table: "DersAcimlari",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AktifDonemler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DonemYil = table.Column<int>(type: "int", nullable: false),
                    Donem = table.Column<int>(type: "int", nullable: false),
                    Aktif = table.Column<bool>(type: "bit", nullable: false),
                    BaslangicTarihi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BitisTarihi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Aciklama = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AktifDonemler", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DersAcimlari_AsalFakulteId",
                table: "DersAcimlari",
                column: "AsalFakulteId");

            migrationBuilder.AddForeignKey(
                name: "FK_DersAcimlari_Fakulteler_AsalFakulteId",
                table: "DersAcimlari",
                column: "AsalFakulteId",
                principalTable: "Fakulteler",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DersAcimlari_Fakulteler_AsalFakulteId",
                table: "DersAcimlari");

            migrationBuilder.DropTable(
                name: "AktifDonemler");

            migrationBuilder.DropIndex(
                name: "IX_DersAcimlari_AsalFakulteId",
                table: "DersAcimlari");

            migrationBuilder.DropColumn(
                name: "AsalFakulteId",
                table: "DersAcimlari");

            migrationBuilder.DropColumn(
                name: "TransferEdildi",
                table: "DersAcimlari");
        }
    }
}
