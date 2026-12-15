using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GastosMiscelaneos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GastosMiscelaneos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FechaOperativa = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false),
                    Concepto = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    MontoCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    ClaveIdempotencia = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    HuellaSolicitud = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Anulado = table.Column<bool>(type: "INTEGER", nullable: false),
                    FechaAnulacion = table.Column<string>(type: "TEXT", nullable: true),
                    MotivoAnulacion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GastosMiscelaneos", x => x.Id);
                    table.CheckConstraint("CK_GastosMiscelaneos_Monto", "MontoCentavos > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_GastosMiscelaneos_ClaveIdempotencia",
                table: "GastosMiscelaneos",
                column: "ClaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GastosMiscelaneos_FechaOperativa",
                table: "GastosMiscelaneos",
                column: "FechaOperativa");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GastosMiscelaneos");
        }
    }
}
