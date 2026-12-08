using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categorias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Orden = table.Column<int>(type: "INTEGER", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categorias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Comandas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FechaOperativa = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    NumeroDiario = table.Column<int>(type: "INTEGER", nullable: false),
                    TipoPedido = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    NombreCliente = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    ObservacionesGenerales = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false),
                    TotalCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    EstadoPago = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    FechaPago = table.Column<string>(type: "TEXT", nullable: true),
                    ClaveIdempotencia = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    HuellaSolicitud = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Comandas", x => x.Id);
                    table.CheckConstraint("CK_Comandas_Numero", "NumeroDiario > 0");
                    table.CheckConstraint("CK_Comandas_Total", "TotalCentavos >= 0");
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracionAdministracion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PinHash = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    PinSalt = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Iteraciones = table.Column<int>(type: "INTEGER", nullable: false),
                    FechaActualizacion = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionAdministracion", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlantillasPedido",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    Orden = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlantillasPedido", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Productos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CategoriaId = table.Column<int>(type: "INTEGER", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Unidad = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    PrecioCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Activo = table.Column<bool>(type: "INTEGER", nullable: false),
                    Orden = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Productos", x => x.Id);
                    table.CheckConstraint("CK_Productos_Precio", "PrecioCentavos >= 0");
                    table.ForeignKey(
                        name: "FK_Productos_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TrabajosImpresion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ComandaId = table.Column<Guid>(type: "TEXT", nullable: true),
                    NumeroIntento = table.Column<int>(type: "INTEGER", nullable: false),
                    TipoImpresion = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false),
                    FechaEnvio = table.Column<string>(type: "TEXT", nullable: true),
                    FechaResultado = table.Column<string>(type: "TEXT", nullable: true),
                    MensajeError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    IdTransporte = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    FechaReporte = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrabajosImpresion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrabajosImpresion_Comandas_ComandaId",
                        column: x => x.ComandaId,
                        principalTable: "Comandas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DetalleComandas",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ComandaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductoId = table.Column<int>(type: "INTEGER", nullable: false),
                    NombreProducto = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Cantidad = table.Column<int>(type: "INTEGER", nullable: false),
                    PrecioUnitarioCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    SubtotalCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Observaciones = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DetalleComandas", x => x.Id);
                    table.CheckConstraint("CK_DetalleComandas_Cantidad", "Cantidad > 0");
                    table.CheckConstraint("CK_DetalleComandas_Precio", "PrecioUnitarioCentavos >= 0");
                    table.CheckConstraint("CK_DetalleComandas_Subtotal", "SubtotalCentavos >= 0");
                    table.ForeignKey(
                        name: "FK_DetalleComandas_Comandas_ComandaId",
                        column: x => x.ComandaId,
                        principalTable: "Comandas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DetalleComandas_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlantillaPedidoDetalles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PlantillaId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProductoId = table.Column<int>(type: "INTEGER", nullable: false),
                    Cantidad = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlantillaPedidoDetalles", x => x.Id);
                    table.CheckConstraint("CK_PlantillaDetalles_Cantidad", "Cantidad > 0");
                    table.ForeignKey(
                        name: "FK_PlantillaPedidoDetalles_PlantillasPedido_PlantillaId",
                        column: x => x.PlantillaId,
                        principalTable: "PlantillasPedido",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PlantillaPedidoDetalles_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Categorias_Orden",
                table: "Categorias",
                column: "Orden");

            migrationBuilder.CreateIndex(
                name: "IX_Comandas_ClaveIdempotencia",
                table: "Comandas",
                column: "ClaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Comandas_FechaOperativa_FechaCreacion",
                table: "Comandas",
                columns: new[] { "FechaOperativa", "FechaCreacion" });

            migrationBuilder.CreateIndex(
                name: "IX_Comandas_FechaOperativa_NumeroDiario",
                table: "Comandas",
                columns: new[] { "FechaOperativa", "NumeroDiario" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DetalleComandas_ComandaId",
                table: "DetalleComandas",
                column: "ComandaId");

            migrationBuilder.CreateIndex(
                name: "IX_DetalleComandas_ProductoId",
                table: "DetalleComandas",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_PlantillaPedidoDetalles_PlantillaId",
                table: "PlantillaPedidoDetalles",
                column: "PlantillaId");

            migrationBuilder.CreateIndex(
                name: "IX_PlantillaPedidoDetalles_ProductoId",
                table: "PlantillaPedidoDetalles",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_PlantillasPedido_Orden",
                table: "PlantillasPedido",
                column: "Orden");

            migrationBuilder.CreateIndex(
                name: "IX_Productos_CategoriaId_Orden",
                table: "Productos",
                columns: new[] { "CategoriaId", "Orden" });

            migrationBuilder.CreateIndex(
                name: "IX_TrabajosImpresion_ComandaId",
                table: "TrabajosImpresion",
                column: "ComandaId");

            migrationBuilder.CreateIndex(
                name: "IX_TrabajosImpresion_Estado_FechaCreacion",
                table: "TrabajosImpresion",
                columns: new[] { "Estado", "FechaCreacion" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracionAdministracion");

            migrationBuilder.DropTable(
                name: "DetalleComandas");

            migrationBuilder.DropTable(
                name: "PlantillaPedidoDetalles");

            migrationBuilder.DropTable(
                name: "TrabajosImpresion");

            migrationBuilder.DropTable(
                name: "PlantillasPedido");

            migrationBuilder.DropTable(
                name: "Productos");

            migrationBuilder.DropTable(
                name: "Comandas");

            migrationBuilder.DropTable(
                name: "Categorias");
        }
    }
}
