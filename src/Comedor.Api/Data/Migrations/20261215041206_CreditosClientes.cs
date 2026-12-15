using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreditosClientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ClienteCreditoId",
                table: "TrabajosImpresion",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClienteCreditoId",
                table: "Comandas",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ClientesCredito",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Nota = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    Activo = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientesCredito", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AbonosCredito",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ClienteCreditoId = table.Column<int>(type: "INTEGER", nullable: false),
                    MontoCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Nota = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false),
                    FechaOperativa = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    ClaveIdempotencia = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    HuellaSolicitud = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Anulado = table.Column<bool>(type: "INTEGER", nullable: false),
                    FechaAnulacion = table.Column<string>(type: "TEXT", nullable: true),
                    MotivoAnulacion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AbonosCredito", x => x.Id);
                    table.CheckConstraint("CK_AbonosCredito_Monto", "MontoCentavos > 0");
                    table.ForeignKey(
                        name: "FK_AbonosCredito_ClientesCredito_ClienteCreditoId",
                        column: x => x.ClienteCreditoId,
                        principalTable: "ClientesCredito",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrabajosImpresion_ClienteCreditoId",
                table: "TrabajosImpresion",
                column: "ClienteCreditoId");

            migrationBuilder.CreateIndex(
                name: "IX_Comandas_ClienteCreditoId",
                table: "Comandas",
                column: "ClienteCreditoId");

            migrationBuilder.CreateIndex(
                name: "IX_AbonosCredito_ClaveIdempotencia",
                table: "AbonosCredito",
                column: "ClaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AbonosCredito_ClienteCreditoId_FechaCreacion",
                table: "AbonosCredito",
                columns: new[] { "ClienteCreditoId", "FechaCreacion" });

            migrationBuilder.CreateIndex(
                name: "IX_ClientesCredito_Nombre",
                table: "ClientesCredito",
                column: "Nombre",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Comandas_ClientesCredito_ClienteCreditoId",
                table: "Comandas",
                column: "ClienteCreditoId",
                principalTable: "ClientesCredito",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TrabajosImpresion_ClientesCredito_ClienteCreditoId",
                table: "TrabajosImpresion",
                column: "ClienteCreditoId",
                principalTable: "ClientesCredito",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Comandas_ClientesCredito_ClienteCreditoId",
                table: "Comandas");

            migrationBuilder.DropForeignKey(
                name: "FK_TrabajosImpresion_ClientesCredito_ClienteCreditoId",
                table: "TrabajosImpresion");

            migrationBuilder.DropTable(
                name: "AbonosCredito");

            migrationBuilder.DropTable(
                name: "ClientesCredito");

            migrationBuilder.DropIndex(
                name: "IX_TrabajosImpresion_ClienteCreditoId",
                table: "TrabajosImpresion");

            migrationBuilder.DropIndex(
                name: "IX_Comandas_ClienteCreditoId",
                table: "Comandas");

            migrationBuilder.DropColumn(
                name: "ClienteCreditoId",
                table: "TrabajosImpresion");

            migrationBuilder.DropColumn(
                name: "ClienteCreditoId",
                table: "Comandas");
        }
    }
}
