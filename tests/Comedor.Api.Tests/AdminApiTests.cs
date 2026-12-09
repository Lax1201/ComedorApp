using System.Net;
using System.Net.Http.Json;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.Data.Sqlite;

namespace Comedor.Api.Tests;

public sealed class AdminApiTests
{
    [Fact]
    public async Task Login_ProtegeLosEndpointsAdministrativos()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        _ = await factory.SembrarCatalogoAsync();

        var sinToken = await client.GetAsync("/api/admin/categorias");
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);

        var token = await PruebasHttp.LoginAdminAsync(client);
        var conToken = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Get,
            "/api/admin/categorias",
            token));
        Assert.Equal(HttpStatusCode.OK, conToken.StatusCode);

        var logout = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/logout",
            token));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var despues = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Get,
            "/api/admin/categorias",
            token));
        Assert.Equal(HttpStatusCode.Unauthorized, despues.StatusCode);
    }

    [Fact]
    public async Task Login_BloqueaTrasCincoIntentosFallidos()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        _ = await factory.SembrarCatalogoAsync();

        var estados = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            var respuesta = await client.PostAsJsonAsync(
                "/api/admin/login",
                new { pin = "9999" },
                PruebasHttp.Json);
            estados.Add(respuesta.StatusCode);
        }

        Assert.Equal(
            new[]
            {
                HttpStatusCode.Unauthorized,
                HttpStatusCode.Unauthorized,
                HttpStatusCode.Unauthorized,
                HttpStatusCode.Unauthorized,
                HttpStatusCode.Unauthorized,
                HttpStatusCode.TooManyRequests,
            },
            estados);
    }

    [Fact]
    public async Task CRUD_AdministraCategoriasProductosYPlantillas()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        _ = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);

        var crearCategoria = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/categorias",
            token,
            new { nombre = "Admin categoría", orden = 9, activa = true }));
        Assert.Equal(HttpStatusCode.Created, crearCategoria.StatusCode);
        var categoria = await crearCategoria.Content.ReadFromJsonAsync<CategoriaDto>(PruebasHttp.Json);
        Assert.NotNull(categoria);

        var crearProducto = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/productos",
            token,
            new
            {
                categoriaId = categoria!.Id,
                nombre = "Producto admin",
                unidad = "porción",
                precioCentavos = 1234,
                activo = true,
                orden = 1,
                opcionesPreparacion = new[] { "Frío", "Caliente" },
            }));
        Assert.Equal(HttpStatusCode.Created, crearProducto.StatusCode);
        var producto = await crearProducto.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.NotNull(producto);
        Assert.Equal(1234, producto!.PrecioCentavos);
        Assert.Equal(new[] { "Frío", "Caliente" }, producto.OpcionesPreparacion);

        var actualizarProducto = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Put,
            $"/api/admin/productos/{producto.Id}",
            token,
            new
            {
                categoriaId = categoria.Id,
                nombre = "Producto admin",
                unidad = "porción",
                precioCentavos = 2345,
                activo = true,
                orden = 1,
                opcionesPreparacion = new[] { "Frío", "Caliente", "Tibio" },
            }));
        Assert.Equal(HttpStatusCode.OK, actualizarProducto.StatusCode);

        var publicos = await client.GetFromJsonAsync<ProductoDto[]>("/api/productos", PruebasHttp.Json);
        Assert.Contains(publicos!, p => p.Id == producto.Id && p.PrecioCentavos == 2345);
        Assert.Contains(
            publicos!,
            p => p.Id == producto.Id
                 && p.OpcionesPreparacion.SequenceEqual(new[] { "Frío", "Caliente", "Tibio" }));

        var crearPlantilla = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/plantillas",
            token,
            new
            {
                nombre = "Plantilla admin",
                activa = true,
                orden = 1,
                componentes = new[] { new { productoId = producto.Id, cantidad = 2 } },
            }));
        Assert.Equal(HttpStatusCode.Created, crearPlantilla.StatusCode);
        var plantilla = await crearPlantilla.Content.ReadFromJsonAsync<PlantillaDto>(PruebasHttp.Json);
        Assert.NotNull(plantilla);
        Assert.Equal(4690, plantilla!.PrecioTotalCentavos);

        var publicas = await client.GetFromJsonAsync<PlantillaDto[]>("/api/plantillas", PruebasHttp.Json);
        Assert.Contains(publicas!, p => p.Id == plantilla.Id);

        var desactivar = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Put,
            $"/api/admin/productos/{producto.Id}",
            token,
            new
            {
                categoriaId = categoria.Id,
                nombre = "Producto admin",
                unidad = "porción",
                precioCentavos = 2345,
                activo = false,
                orden = 1,
                opcionesPreparacion = new[] { "Frío", "Caliente", "Tibio" },
            }));
        Assert.Equal(HttpStatusCode.OK, desactivar.StatusCode);

        publicas = await client.GetFromJsonAsync<PlantillaDto[]>("/api/plantillas", PruebasHttp.Json);
        Assert.DoesNotContain(publicas!, p => p.Id == plantilla.Id);

        var borrarCategoriaConProductos = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Delete,
            $"/api/admin/categorias/{categoria.Id}",
            token));
        Assert.Equal(HttpStatusCode.Conflict, borrarCategoriaConProductos.StatusCode);

        var borrarPlantilla = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Delete,
            $"/api/admin/plantillas/{plantilla.Id}",
            token));
        Assert.Equal(HttpStatusCode.NoContent, borrarPlantilla.StatusCode);
    }

    [Fact]
    public async Task EstadoYRespaldo_InformanYGeneranArchivoConsistente()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2);
        Assert.NotNull(comanda);

        var estadoRespuesta = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Get,
            "/api/admin/estado",
            token));
        Assert.Equal(HttpStatusCode.OK, estadoRespuesta.StatusCode);
        var estado = await estadoRespuesta.Content.ReadFromJsonAsync<EstadoAdminRespuesta>(PruebasHttp.Json);
        Assert.NotNull(estado);
        Assert.Equal("Ok", estado!.SaludImpresora.Estado);
        Assert.True(estado.TamanoBaseDatosBytes > 0);
        Assert.True(estado.OrdenesHoy >= 1);

        var respaldoRespuesta = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/respaldo",
            token));
        Assert.Equal(HttpStatusCode.OK, respaldoRespuesta.StatusCode);
        var respaldo = await respaldoRespuesta.Content.ReadFromJsonAsync<RespaldoRespuesta>(PruebasHttp.Json);
        Assert.NotNull(respaldo);
        Assert.True(File.Exists(respaldo!.Ruta));
        Assert.True(respaldo.TamanoBytes > 0);

        await using var conexion = new SqliteConnection($"Data Source={respaldo.Ruta}");
        await conexion.OpenAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT COUNT(*) FROM Comandas;";
        var cantidad = Convert.ToInt64(await comando.ExecuteScalarAsync());
        Assert.Equal(1, cantidad);

        var estadoFinalRespuesta = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Get,
            "/api/admin/estado",
            token));
        var estadoFinal = await estadoFinalRespuesta.Content.ReadFromJsonAsync<EstadoAdminRespuesta>(PruebasHttp.Json);
        Assert.Equal(respaldo.Ruta, estadoFinal!.UltimoRespaldo);
    }

    [Fact]
    public async Task PruebaDeImpresionAdministrativa_LlegaAEstadoFinal()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        _ = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);

        var respuesta = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/impresion/prueba",
            token,
            new { tipo = "ticket" }));
        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
        var enviada = await respuesta.Content.ReadFromJsonAsync<PruebaEnviadaRespuesta>(PruebasHttp.Json);
        Assert.NotNull(enviada);

        PruebaImpresionRespuesta? prueba = null;
        for (var intento = 0; intento < 100; intento++)
        {
            var consulta = await client.SendAsync(PruebasHttp.ConToken(
                HttpMethod.Get,
                $"/api/admin/impresion/prueba/{enviada!.IdPrueba}",
                token));
            prueba = await consulta.Content.ReadFromJsonAsync<PruebaImpresionRespuesta>(PruebasHttp.Json);
            if (prueba?.Estado is "VERIFICADO" or "ERROR" or "RESULTADO_INCIERTO")
            {
                break;
            }

            await Task.Delay(100);
        }

        Assert.NotNull(prueba);
        Assert.Equal("VERIFICADO", prueba!.Estado);
    }
}
