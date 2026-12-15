using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdicionesComanda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "NumeroRonda",
                table: "TrabajosImpresion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "NumeroRonda",
                table: "DetalleComandas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "AdicionesComanda",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ComandaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroRonda = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    ClaveIdempotencia = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    HuellaSolicitud = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    SubtotalCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false),
                    TrabajoImpresionId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdicionesComanda", x => x.Id);
                    table.CheckConstraint("CK_AdicionesComanda_Ronda", "NumeroRonda > 0");
                    table.CheckConstraint("CK_AdicionesComanda_Subtotal", "SubtotalCentavos >= 0");
                    table.ForeignKey(
                        name: "FK_AdicionesComanda_Comandas_ComandaId",
                        column: x => x.ComandaId,
                        principalTable: "Comandas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AdicionesComanda_TrabajosImpresion_TrabajoImpresionId",
                        column: x => x.TrabajoImpresionId,
                        principalTable: "TrabajosImpresion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdicionesComanda_ClaveIdempotencia",
                table: "AdicionesComanda",
                column: "ClaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdicionesComanda_ComandaId_NumeroRonda",
                table: "AdicionesComanda",
                columns: new[] { "ComandaId", "NumeroRonda" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdicionesComanda_TrabajoImpresionId",
                table: "AdicionesComanda",
                column: "TrabajoImpresionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdicionesComanda");

            migrationBuilder.DropColumn(
                name: "NumeroRonda",
                table: "TrabajosImpresion");

            migrationBuilder.DropColumn(
                name: "NumeroRonda",
                table: "DetalleComandas");
        }
    }
}
