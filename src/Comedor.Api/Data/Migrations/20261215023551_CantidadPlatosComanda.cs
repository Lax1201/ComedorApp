using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CantidadPlatosComanda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CantidadPlatos",
                table: "Comandas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CantidadPlatos",
                table: "Comandas");
        }
    }
}
