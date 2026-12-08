using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class ComandasApiTests
{
    [Fact]
    public async Task CrearComanda_CalculaTotalesYGuardaTrabajoEnLaMismaTransaccion()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var clave = Guid.NewGuid().ToString();

        var (respuesta, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            clave,
            cantidad: 2,
            segundoProductoId: catalogo.ProductoC);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(comanda);
        Assert.Equal(2500, comanda!.TotalCentavos);
        Assert.Equal("SIN_PAGAR", comanda.EstadoPago);
        Assert.Equal("PENDIENTE", comanda.EstadoImpresion);
        Assert.Equal(1, comanda.NumeroDiario);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            Assert.Equal(1, await db.Comandas.CountAsync());
            Assert.Equal(1, await db.TrabajosImpresion.CountAsync());
            var trabajo = await db.TrabajosImpresion.SingleAsync();
            Assert.Equal(TipoImpresion.ORIGINAL, trabajo.TipoImpresion);
            Assert.Equal(1, trabajo.NumeroIntento);
        }

        var final = await PruebasHttp.EsperarEstadoImpresionAsync(client, comanda.Id, "VERIFICADO");
        Assert.Equal("VERIFICADO", final.Resumen.EstadoImpresion);
        Assert.Single(final.Trabajos);
        Assert.Equal("VERIFICADO", final.Trabajos[0].Estado);
        Assert.False(string.IsNullOrWhiteSpace(final.Trabajos[0].IdTransporte));
        Assert.NotNull(final.Trabajos[0].FechaResultado);
    }

    [Fact]
    public async Task Idempotencia_MismaClaveYMismaHuella_DevuelveLaComandaOriginal()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var clave = Guid.NewGuid().ToString();

        var (primera, comanda) = await PruebasHttp.CrearComandaAsync(client, catalogo.ProductoA, clave, cantidad: 2);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.NotNull(comanda);

        var (segunda, repetida) = await PruebasHttp.CrearComandaAsync(client, catalogo.ProductoA, clave, cantidad: 2);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.NotNull(repetida);
        Assert.True(repetida!.Reutilizada);
        Assert.Equal(comanda!.Id, repetida.Id);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await db.Comandas.CountAsync());
        Assert.Equal(1, await db.TrabajosImpresion.CountAsync());
    }

    [Fact]
    public async Task Idempotencia_MismaClaveYHuellaDistinta_Devuelve409()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var clave = Guid.NewGuid().ToString();

        var (primera, _) = await PruebasHttp.CrearComandaAsync(client, catalogo.ProductoA, clave, cantidad: 1);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);

        var (segunda, _) = await PruebasHttp.CrearComandaAsync(client, catalogo.ProductoA, clave, cantidad: 3);
        Assert.Equal(HttpStatusCode.Conflict, segunda.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await db.Comandas.CountAsync());
    }

    [Fact]
    public async Task Idempotencia_EnviosSimultaneosConLaMismaClave_CreanUnaSolaComanda()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var clave = Guid.NewGuid().ToString();

        var tareas = Enumerable.Range(0, 2)
            .Select(_ => PruebasHttp.CrearComandaAsync(client, catalogo.ProductoB, clave, cantidad: 1))
            .ToArray();

        var resultados = await Task.WhenAll(tareas);
        var codigos = resultados.Select(r => r.Respuesta.StatusCode).OrderBy(c => (int)c).ToArray();
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Created }, codigos);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await db.Comandas.CountAsync());
        Assert.Equal(1, await db.TrabajosImpresion.CountAsync());
    }

    [Fact]
    public async Task Numeracion_ConcurrenteEsUnicaYConsecutiva()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        const int cantidad = 8;
        var tareas = Enumerable.Range(0, cantidad)
            .Select(i => PruebasHttp.CrearComandaAsync(
                client,
                catalogo.ProductoA,
                Guid.NewGuid().ToString(),
                cantidad: 1,
                nombre: $"Cliente {i}"))
            .ToArray();

        var resultados = await Task.WhenAll(tareas);
        Assert.All(resultados, r => Assert.Equal(HttpStatusCode.Created, r.Respuesta.StatusCode));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        var numeros = await db.Comandas
            .AsNoTracking()
            .OrderBy(c => c.NumeroDiario)
            .Select(c => c.NumeroDiario)
            .ToListAsync();

        Assert.Equal(Enumerable.Range(1, cantidad), numeros);
        Assert.Equal(cantidad, await db.Comandas.CountAsync());
    }

    [Fact]
    public async Task Pago_EsIdempotenteYRegistraFecha()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString());

        Assert.NotNull(comanda);
        var primera = await client.PutAsync($"/api/comandas/{comanda!.Id}/pago", null);
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        var detalle1 = await primera.Content.ReadFromJsonAsync<ComandaDetalleDto>(PruebasHttp.Json);

        var segunda = await client.PutAsync($"/api/comandas/{comanda.Id}/pago", null);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        var detalle2 = await segunda.Content.ReadFromJsonAsync<ComandaDetalleDto>(PruebasHttp.Json);

        Assert.Equal("PAGADA", detalle1!.Resumen.EstadoPago);
        Assert.NotNull(detalle1.Resumen.FechaPago);
        Assert.Equal(detalle1.Resumen.FechaPago, detalle2!.Resumen.FechaPago);
    }

    [Fact]
    public async Task Reimpresion_CreaTrabajoNuevoConIntentoIncremental()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 1);

        Assert.NotNull(comanda);
        await PruebasHttp.EsperarEstadoImpresionAsync(client, comanda!.Id, "VERIFICADO");

        var respuesta = await client.PostAsync($"/api/impresion/comanda/{comanda.Id}/reimprimir", null);
        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
        var reimpresion = await respuesta.Content.ReadFromJsonAsync<ReimpresionRespuesta>(PruebasHttp.Json);
        Assert.NotNull(reimpresion);
        Assert.Equal(2, reimpresion!.NumeroIntento);

        var final = await PruebasHttp.EsperarDetalleAsync(
            client,
            comanda.Id,
            d => d.Trabajos.Count == 2
                 && d.Trabajos.All(t => t.Estado is "VERIFICADO" or "ERROR" or "RESULTADO_INCIERTO"));

        Assert.Contains(final.Trabajos, t => t.TipoImpresion == "ORIGINAL" && t.NumeroIntento == 1);
        Assert.Contains(final.Trabajos, t => t.TipoImpresion == "REIMPRESION" && t.NumeroIntento == 2);
    }

    [Fact]
    public async Task PreciosHistoricos_NoCambianEnComandasAnteriores()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, original) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2);
        Assert.NotNull(original);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var producto = await db.Productos.SingleAsync(p => p.Id == catalogo.ProductoA);
            producto.PrecioCentavos = 2000;
            await db.SaveChangesAsync();
        }

        var detalleOriginal = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{original!.Id}",
            PruebasHttp.Json);
        Assert.Equal(1000, detalleOriginal!.Lineas[0].PrecioUnitarioCentavos);
        Assert.Equal(2000, detalleOriginal.Lineas[0].SubtotalCentavos);

        var (_, nueva) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2);
        Assert.NotNull(nueva);
        Assert.Equal(4000, nueva!.TotalCentavos);
    }

    [Fact]
    public async Task ListadoYBusqueda_PorFechaNumeroYNombre()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, ana) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            nombre: "Ana",
            tipo: "PARA_LLEVAR");
        var (_, beto) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoB,
            Guid.NewGuid().ToString(),
            nombre: "Beto");

        Assert.NotNull(ana);
        Assert.Equal("PARA_LLEVAR", ana!.TipoPedido);

        var lista = await client.GetFromJsonAsync<ListaComandasDto>("/api/comandas", PruebasHttp.Json);
        Assert.NotNull(lista);
        Assert.Equal(2, lista!.Total);

        var porNombre = await client.GetFromJsonAsync<ListaComandasDto>("/api/comandas?q=Ana", PruebasHttp.Json);
        Assert.Single(porNombre!.Items);
        Assert.Equal("Ana", porNombre.Items[0].NombreCliente);

        var porNumero = await client.GetFromJsonAsync<ListaComandasDto>(
            $"/api/comandas?q={ana!.NumeroDiario}",
            PruebasHttp.Json);
        Assert.Contains(porNumero!.Items, c => c.Id == ana.Id && c.Id != beto!.Id);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/por-numero/{ana.FechaOperativa}/{ana.NumeroDiario}",
            PruebasHttp.Json);
        Assert.Equal(ana.Id, detalle!.Resumen.Id);

        var pago = await client.PutAsync($"/api/comandas/{ana.Id}/pago", null);
        Assert.Equal(HttpStatusCode.OK, pago.StatusCode);

        var pagadas = await client.GetFromJsonAsync<ListaComandasDto>(
            $"/api/comandas?fecha={ana.FechaOperativa}&estadoPago=PAGADA",
            PruebasHttp.Json);
        Assert.Single(pagadas!.Items);
        Assert.Equal(ana.Id, pagadas.Items[0].Id);

        var sinPagar = await client.GetFromJsonAsync<ListaComandasDto>(
            $"/api/comandas?fecha={ana.FechaOperativa}&estadoPago=SIN_PAGAR",
            PruebasHttp.Json);
        Assert.Single(sinPagar!.Items);
        Assert.Equal(beto!.Id, sinPagar.Items[0].Id);
    }

    [Fact]
    public async Task Validaciones_RechazanSolicitudesInvalidas()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var sinClave = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "PARA_AQUI",
                nombreCliente = "Cliente",
                lineas = new[] { new { productoId = catalogo.ProductoA, cantidad = 1 } },
            });
        Assert.Equal(HttpStatusCode.BadRequest, sinClave.StatusCode);

        var tipoInvalido = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "MESA",
                nombreCliente = "Cliente",
                lineas = new[] { new { productoId = catalogo.ProductoA, cantidad = 1 } },
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, tipoInvalido.StatusCode);

        var sinNombre = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "PARA_AQUI",
                nombreCliente = "   ",
                lineas = new[] { new { productoId = catalogo.ProductoA, cantidad = 1 } },
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, sinNombre.StatusCode);

        var cantidadCero = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "PARA_AQUI",
                nombreCliente = "Cliente",
                lineas = new[] { new { productoId = catalogo.ProductoA, cantidad = 0 } },
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, cantidadCero.StatusCode);

        var productoInactivo = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "PARA_AQUI",
                nombreCliente = "Cliente",
                lineas = new[] { new { productoId = catalogo.ProductoInactivo, cantidad = 1 } },
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, productoInactivo.StatusCode);

        var sinLineas = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "PARA_AQUI",
                nombreCliente = "Cliente",
                lineas = Array.Empty<object>(),
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, sinLineas.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(0, await db.Comandas.CountAsync());
    }
}
