using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OpcionesPreparacionProducto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OpcionesPreparacionJson",
                table: "Productos",
                type: "TEXT",
                maxLength: 1000,
                nullable: false,
                defaultValueSql: "'[]'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OpcionesPreparacionJson",
                table: "Productos");
        }
    }
}
