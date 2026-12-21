using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comedor.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CategoriasSimplesImagenProducto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImagenArchivo",
                table: "Productos",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql("""
                INSERT INTO "Categorias" ("Nombre", "Orden", "Activa")
                SELECT 'Comidas', 1, 1
                WHERE NOT EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Comidas');
                UPDATE "Categorias" SET "Orden" = 1, "Activa" = 1 WHERE "Nombre" = 'Comidas';

                INSERT INTO "Categorias" ("Nombre", "Orden", "Activa")
                SELECT 'Cafés', 2, 1
                WHERE NOT EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Cafés');
                UPDATE "Categorias" SET "Orden" = 2, "Activa" = 1 WHERE "Nombre" = 'Cafés';

                INSERT INTO "Categorias" ("Nombre", "Orden", "Activa")
                SELECT 'Lácteos', 3, 1
                WHERE NOT EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Lácteos');
                UPDATE "Categorias" SET "Orden" = 3, "Activa" = 1 WHERE "Nombre" = 'Lácteos';

                INSERT INTO "Categorias" ("Nombre", "Orden", "Activa")
                SELECT 'Extras', 4, 1
                WHERE NOT EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Extras');
                UPDATE "Categorias" SET "Orden" = 4, "Activa" = 1 WHERE "Nombre" = 'Extras';

                INSERT INTO "Categorias" ("Nombre", "Orden", "Activa")
                SELECT 'Bebidas', 5, 1
                WHERE NOT EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Bebidas');
                UPDATE "Categorias" SET "Orden" = 5, "Activa" = 1 WHERE "Nombre" = 'Bebidas';

                UPDATE "Productos"
                SET "CategoriaId" = (
                    SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Comidas' ORDER BY "Id" LIMIT 1
                )
                WHERE "Nombre" IN (
                    'Gallopinto', 'Huevo', 'Huevo Ranchero', 'Huevo con Chorizo',
                    'Huevo con Jamon', 'Chorizo Criollo', 'Chorizo Parillero', 'Frito de Cerdo',
                    'Carne Desmenuzada', 'Leche agria con tortilla', 'Repocheta', 'Pan con Carne',
                    'Pan con jamon'
                )
                AND "CategoriaId" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                AND EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Comidas');

                UPDATE "Productos"
                SET "CategoriaId" = (
                    SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Cafés' ORDER BY "Id" LIMIT 1
                )
                WHERE "Nombre" IN ('Cafe Negro', 'Cafe Con Leche')
                AND "CategoriaId" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                AND EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Cafés');

                UPDATE "Productos"
                SET "CategoriaId" = (
                    SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Lácteos' ORDER BY "Id" LIMIT 1
                )
                WHERE "Nombre" IN ('Queso', 'Crema', 'Cuajada fresca', 'Cuajadita', 'Leche sola')
                AND "CategoriaId" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                AND EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Lácteos');

                UPDATE "Productos"
                SET "CategoriaId" = (
                    SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Extras' ORDER BY "Id" LIMIT 1
                )
                WHERE "Nombre" IN (
                    'Tortilla', 'Pan', 'Pan Con mantequilla', 'Frijoles', 'Maduro Frito',
                    'Platanito', 'Pico de Gallo', 'Tomate Frito', 'Salchichon', 'Jamon', 'Cebollita'
                )
                AND "CategoriaId" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                AND EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Extras');

                UPDATE "Productos"
                SET "CategoriaId" = (
                    SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Bebidas' ORDER BY "Id" LIMIT 1
                )
                WHERE "Nombre" IN (
                    'Fresco de Cacao', 'Fresco de Calala', 'Fresco de Chia-Tamarindo',
                    'Fresco de Guayaba', 'Big Cola 360 ML', 'Big Cola 500 ML'
                )
                AND "CategoriaId" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                AND EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Bebidas');

                UPDATE "Productos"
                SET "CategoriaId" = (
                    SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Extras' ORDER BY "Id" LIMIT 1
                )
                WHERE "Nombre" = 'Empaque'
                AND "CategoriaId" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                AND EXISTS (SELECT 1 FROM "Categorias" WHERE "Nombre" = 'Extras');

                UPDATE "Productos" SET "Activo" = 0, "Orden" = 999 WHERE "Nombre" = 'Empaque';

                UPDATE "Productos" SET "Orden" = 10 WHERE "Nombre" = 'Gallopinto' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 20 WHERE "Nombre" = 'Huevo' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 30 WHERE "Nombre" = 'Cafe Negro' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 40 WHERE "Nombre" = 'Queso' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 50 WHERE "Nombre" = 'Tortilla' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 60 WHERE "Nombre" = 'Pan' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 70 WHERE "Nombre" = 'Chorizo Parillero' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 80 WHERE "Nombre" = 'Leche agria con tortilla' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 90 WHERE "Nombre" = 'Maduro Frito' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 100 WHERE "Nombre" = 'Frijoles' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 110 WHERE "Nombre" = 'Cafe Con Leche' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 120 WHERE "Nombre" = 'Repocheta' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 130 WHERE "Nombre" = 'Crema' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 140 WHERE "Nombre" = 'Huevo Ranchero' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 150 WHERE "Nombre" = 'Pico de Gallo' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 160 WHERE "Nombre" = 'Pan Con mantequilla' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 170 WHERE "Nombre" = 'Huevo con Chorizo' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 180 WHERE "Nombre" = 'Frito de Cerdo' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 190 WHERE "Nombre" = 'Salchichon' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 200 WHERE "Nombre" = 'Fresco de Calala' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 210 WHERE "Nombre" = 'Fresco de Guayaba' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 220 WHERE "Nombre" = 'Chorizo Criollo' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 230 WHERE "Nombre" = 'Huevo con Jamon' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 240 WHERE "Nombre" = 'Fresco de Cacao' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 250 WHERE "Nombre" = 'Fresco de Chia-Tamarindo' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 260 WHERE "Nombre" = 'Carne Desmenuzada' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 270 WHERE "Nombre" = 'Pan con jamon' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 280 WHERE "Nombre" = 'Platanito' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 290 WHERE "Nombre" = 'Cuajada fresca' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 300 WHERE "Nombre" = 'Tomate Frito' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 310 WHERE "Nombre" = 'Jamon' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 320 WHERE "Nombre" = 'Cuajadita' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 330 WHERE "Nombre" = 'Big Cola 500 ML' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 340 WHERE "Nombre" = 'Pan con Carne' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 350 WHERE "Nombre" = 'Cebollita' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 360 WHERE "Nombre" = 'Leche sola' AND "Activo" = 1;
                UPDATE "Productos" SET "Orden" = 370 WHERE "Nombre" = 'Big Cola 360 ML' AND "Activo" = 1;

                DELETE FROM "Categorias"
                WHERE "Id" IN (SELECT "Id" FROM "Categorias" WHERE "Nombre" = 'Desayunos')
                  AND "Id" NOT IN (SELECT DISTINCT "CategoriaId" FROM "Productos");

                UPDATE "Categorias" SET "Activa" = 0
                WHERE "Nombre" = 'Desayunos'
                  AND "Id" IN (SELECT DISTINCT "CategoriaId" FROM "Productos");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImagenArchivo",
                table: "Productos");
        }
    }
}
