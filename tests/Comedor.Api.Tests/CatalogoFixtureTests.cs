using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class CatalogoFixtureTests
{
    private static string RutaFixture =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "comedor-20261220.db");

    private static string CopiarFixtureATemporal()
    {
        Assert.True(File.Exists(RutaFixture), $"No existe el fixture {RutaFixture}.");
        var directorio = Path.Combine(
            Path.GetTempPath(),
            "comedor-api-tests",
            $"fixture-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directorio);
        File.Copy(RutaFixture, Path.Combine(directorio, "comedor.db"));
        return directorio;
    }

    [Fact]
    public async Task FixtureReal_SaneaYLaMigracionReorganizaCategoriasSinPerderDatos()
    {
        var directorio = CopiarFixtureATemporal();
        using var factory = new ComedorApiFactory(directorio);

        using (var dbAntes = factory.CrearDbContext())
        {
            Assert.Equal(0, await dbAntes.ConfiguracionesAdministracion.CountAsync());
            var migracionesAntes = (await dbAntes.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Equal(7, migracionesAntes.Count);
            Assert.DoesNotContain(
                migracionesAntes,
                m => m.EndsWith("_CategoriasSimplesImagenProducto", StringComparison.Ordinal));

            var nombres = await dbAntes.Comandas
                .AsNoTracking()
                .Select(c => c.NombreCliente)
                .Distinct()
                .ToListAsync();
            Assert.Equal(112, nombres.Count);
            Assert.All(nombres, nombre => Assert.Matches(@"^Cliente \d{3}$", nombre));
            Assert.Equal(0, await dbAntes.Comandas.CountAsync(
                c => c.ObservacionesGenerales != null && c.ObservacionesGenerales != ""));

            var cliente = await dbAntes.ClientesCredito.AsNoTracking().SingleAsync();
            Assert.Equal("Cliente crédito 1", cliente.Nombre);
            var abono = await dbAntes.AbonosCredito.AsNoTracking().SingleAsync();
            Assert.Equal("Nota de prueba", abono.Nota);
            Assert.Equal(26500, abono.MontoCentavos);
            var gasto = await dbAntes.GastosMiscelaneos.AsNoTracking().SingleAsync();
            Assert.Equal("Gasto de prueba", gasto.Concepto);
            Assert.Equal(125000, gasto.MontoCentavos);
        }

        using var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var migraciones = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains(
                migraciones,
                m => m.EndsWith("_CategoriasSimplesImagenProducto", StringComparison.Ordinal));
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());

            Assert.Equal(209, await db.Comandas.CountAsync());
            Assert.Equal(1691000, await db.Comandas.SumAsync(c => c.TotalCentavos));
            Assert.Equal(860, await db.DetalleComandas.CountAsync());
            Assert.Equal(38, await db.Productos.CountAsync());
            Assert.Equal(37, await db.Productos.CountAsync(p => p.Activo));
            Assert.Equal(4, await db.PlantillasPedido.CountAsync());

            var categorias = await db.Categorias
                .AsNoTracking()
                .OrderBy(c => c.Orden)
                .ToListAsync();
            Assert.Equal(
                new[] { "Comidas", "Cafés", "Lácteos", "Extras", "Bebidas" },
                categorias.Select(c => c.Nombre).ToArray());
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, categorias.Select(c => c.Orden).ToArray());
            Assert.All(categorias, c => Assert.True(c.Activa));
            Assert.DoesNotContain(categorias, c => c.Nombre == "Desayunos");

            var productos = await db.Productos
                .AsNoTracking()
                .Include(p => p.Categoria)
                .ToListAsync();
            var empaque = Assert.Single(productos, p => p.Nombre == "Empaque");
            Assert.False(empaque.Activo);
            Assert.Equal(999, empaque.Orden);
            Assert.Equal("Extras", empaque.Categoria!.Nombre);

            var esperados = new Dictionary<string, (string Categoria, int Orden)>
            {
                ["Gallopinto"] = ("Comidas", 10),
                ["Huevo"] = ("Comidas", 20),
                ["Cafe Negro"] = ("Cafés", 30),
                ["Queso"] = ("Lácteos", 40),
                ["Tortilla"] = ("Extras", 50),
                ["Pan"] = ("Extras", 60),
                ["Chorizo Parillero"] = ("Comidas", 70),
                ["Leche agria con tortilla"] = ("Comidas", 80),
                ["Maduro Frito"] = ("Extras", 90),
                ["Frijoles"] = ("Extras", 100),
                ["Cafe Con Leche"] = ("Cafés", 110),
                ["Repocheta"] = ("Comidas", 120),
                ["Crema"] = ("Lácteos", 130),
                ["Huevo Ranchero"] = ("Comidas", 140),
                ["Pico de Gallo"] = ("Extras", 150),
                ["Pan Con mantequilla"] = ("Extras", 160),
                ["Huevo con Chorizo"] = ("Comidas", 170),
                ["Frito de Cerdo"] = ("Comidas", 180),
                ["Salchichon"] = ("Extras", 190),
                ["Fresco de Calala"] = ("Bebidas", 200),
                ["Fresco de Guayaba"] = ("Bebidas", 210),
                ["Chorizo Criollo"] = ("Comidas", 220),
                ["Huevo con Jamon"] = ("Comidas", 230),
                ["Fresco de Cacao"] = ("Bebidas", 240),
                ["Fresco de Chia-Tamarindo"] = ("Bebidas", 250),
                ["Carne Desmenuzada"] = ("Comidas", 260),
                ["Pan con jamon"] = ("Comidas", 270),
                ["Platanito"] = ("Extras", 280),
                ["Cuajada fresca"] = ("Lácteos", 290),
                ["Tomate Frito"] = ("Extras", 300),
                ["Jamon"] = ("Extras", 310),
                ["Cuajadita"] = ("Lácteos", 320),
                ["Big Cola 500 ML"] = ("Bebidas", 330),
                ["Pan con Carne"] = ("Comidas", 340),
                ["Cebollita"] = ("Extras", 350),
                ["Leche sola"] = ("Lácteos", 360),
                ["Big Cola 360 ML"] = ("Bebidas", 370),
            };

            foreach (var (nombre, (categoria, orden)) in esperados)
            {
                var producto = Assert.Single(productos, p => p.Nombre == nombre);
                Assert.Equal(categoria, producto.Categoria!.Nombre);
                Assert.Equal(orden, producto.Orden);
                Assert.True(producto.Activo);
            }

            Assert.Equal(13, productos.Count(p => p.Activo && p.Categoria!.Nombre == "Comidas"));
            Assert.Equal(2, productos.Count(p => p.Activo && p.Categoria!.Nombre == "Cafés"));
            Assert.Equal(5, productos.Count(p => p.Activo && p.Categoria!.Nombre == "Lácteos"));
            Assert.Equal(11, productos.Count(p => p.Activo && p.Categoria!.Nombre == "Extras"));
            Assert.Equal(6, productos.Count(p => p.Activo && p.Categoria!.Nombre == "Bebidas"));
        }

        _ = await PruebasHttp.LoginAdminAsync(client, "2468");

        var categoriasApi = await client.GetFromJsonAsync<CategoriaDto[]>("/api/categorias", PruebasHttp.Json);
        Assert.NotNull(categoriasApi);
        Assert.Equal(
            new[] { "Comidas", "Cafés", "Lácteos", "Extras", "Bebidas" },
            categoriasApi!.Select(c => c.Nombre).ToArray());

        var productosApi = await client.GetFromJsonAsync<ProductoDto[]>("/api/productos", PruebasHttp.Json);
        Assert.NotNull(productosApi);
        Assert.Equal(37, productosApi!.Length);
        Assert.Equal("Gallopinto", productosApi[0].Nombre);
        Assert.Equal(
            new[] { "Gallopinto", "Huevo", "Cafe Negro", "Queso", "Tortilla" },
            productosApi.Take(5).Select(p => p.Nombre).ToArray());
        Assert.Equal(
            Enumerable.Range(1, 37).Select(i => i * 10).ToArray(),
            productosApi.Select(p => p.Orden).ToArray());
        Assert.All(productosApi, p => Assert.Null(p.ImagenUrl));
        Assert.DoesNotContain(productosApi, p => p.Nombre == "Empaque");

        var comidas = Assert.Single(categoriasApi, c => c.Nombre == "Comidas");
        var productosComidas = await client.GetFromJsonAsync<ProductoDto[]>(
            $"/api/productos?categoriaId={comidas.Id}",
            PruebasHttp.Json);
        Assert.NotNull(productosComidas);
        Assert.Equal(13, productosComidas!.Length);
        Assert.All(productosComidas, p => Assert.Equal(comidas.Id, p.CategoriaId));
        Assert.Equal("Gallopinto", productosComidas[0].Nombre);
        Assert.True(productosComidas.Zip(productosComidas.Skip(1), (a, b) => a.Orden < b.Orden).All(x => x));

        var bebidas = Assert.Single(categoriasApi, c => c.Nombre == "Bebidas");
        var productosBebidas = await client.GetFromJsonAsync<ProductoDto[]>(
            $"/api/productos?categoriaId={bebidas.Id}",
            PruebasHttp.Json);
        Assert.NotNull(productosBebidas);
        Assert.Equal(6, productosBebidas!.Length);
        Assert.All(productosBebidas, p => Assert.Equal("Bebidas", p.CategoriaNombre));
    }
}
