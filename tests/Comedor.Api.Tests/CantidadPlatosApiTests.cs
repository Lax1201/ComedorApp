using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class CantidadPlatosApiTests
{
    [Fact]
    public async Task TresPlatosParaLlevar_MultiplicaDetalleEmpaqueReporteYTicket()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (respuesta, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_LLEVAR",
            cantidadPlatos: 3);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(comanda);
        Assert.Equal(3, comanda!.CantidadPlatos);
        Assert.Equal(1500, comanda.CargoEmpaqueCentavos);
        Assert.Equal(7500, comanda.TotalCentavos);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{comanda.Id}",
            PruebasHttp.Json);
        Assert.NotNull(detalle);
        Assert.Equal(3, detalle!.CantidadPlatos);
        Assert.Equal(3, detalle.Resumen.CantidadPlatos);
        Assert.Equal(1500, detalle.Resumen.CargoEmpaqueCentavos);
        var linea = Assert.Single(detalle.Lineas);
        Assert.Equal(6, linea.Cantidad);
        Assert.Equal(1000, linea.PrecioUnitarioCentavos);
        Assert.Equal(6000, linea.SubtotalCentavos);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var guardada = await db.Comandas
                .AsNoTracking()
                .Include(c => c.Detalles)
                .SingleAsync(c => c.Id == comanda.Id);
            Assert.Equal(3, guardada.CantidadPlatos);
            Assert.Equal(1500, guardada.CargoEmpaqueCentavos);
            Assert.Equal(7500, guardada.TotalCentavos);
            Assert.Equal(6, guardada.Detalles.Single().Cantidad);
            Assert.Equal(6000, guardada.Detalles.Single().SubtotalCentavos);
        }

        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={comanda.FechaOperativa}",
            PruebasHttp.Json);
        Assert.NotNull(reporte);
        Assert.Equal(7500, reporte!.TotalCentavos);
        var lineaProducto = Assert.Single(reporte.Productos, l => l.ProductoId == catalogo.ProductoA);
        Assert.Equal(6, lineaProducto.Cantidad);
        Assert.Equal(6000, lineaProducto.SubtotalCentavos);
        var empaque = Assert.Single(reporte.Productos, l => l.NombreProducto == "Empaque para llevar");
        Assert.Equal(3, empaque.Cantidad);
        Assert.Equal(500, empaque.PrecioUnitarioCentavos);
        Assert.Equal(1500, empaque.SubtotalCentavos);
        Assert.Equal(
            reporte.TotalCentavos,
            reporte.Productos.Sum(l => l.SubtotalCentavos));

        await PruebasHttp.EsperarEstadoImpresionAsync(client, comanda.Id, "VERIFICADO");
        var dumps = Path.Combine(factory.DataDirectory, "dumps");
        var ticket = Directory.GetFiles(dumps, "*.txt")
            .Select(File.ReadAllText)
            .Single(vista => vista.Contains("COMANDA 001", StringComparison.Ordinal));

        Assert.Contains("*** 3 PLATOS IGUALES ***", ticket);
        Assert.Contains("Cada plato:", ticket);
        Assert.Contains("2 x Producto A", ticket);
        Assert.DoesNotContain("6 x Producto A", ticket);
        Assert.Contains("Empaque (3 x C$ 5.00): C$ 15.00", ticket);
        Assert.Contains("TOTAL C$ 75.00", ticket);
    }

    [Fact]
    public async Task TresPlatosParaAqui_NoCobraEmpaque()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (respuesta, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_AQUI",
            cantidadPlatos: 3);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(comanda);
        Assert.Equal(3, comanda!.CantidadPlatos);
        Assert.Equal(0, comanda.CargoEmpaqueCentavos);
        Assert.Equal(6000, comanda.TotalCentavos);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{comanda.Id}",
            PruebasHttp.Json);
        Assert.NotNull(detalle);
        Assert.Equal(6, detalle!.Lineas.Single().Cantidad);
        Assert.Equal(6000, detalle.Lineas.Single().SubtotalCentavos);
    }

    [Fact]
    public async Task CantidadPlatos_ValidaRangoDefaultEIdempotencia()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var sinCampo = await PruebasHttp.PostJsonAsync(
            client,
            "/api/comandas",
            new
            {
                tipoPedido = "PARA_AQUI",
                nombreCliente = "Cliente",
                lineas = new[] { new { productoId = catalogo.ProductoA, cantidad = 1 } },
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Created, sinCampo.StatusCode);
        var comandaDefault = await sinCampo.Content.ReadFromJsonAsync<ComandaResumenDto>(PruebasHttp.Json);
        Assert.NotNull(comandaDefault);
        Assert.Equal(1, comandaDefault!.CantidadPlatos);
        Assert.Equal(1000, comandaDefault.TotalCentavos);

        foreach (var invalida in new[] { 0, 51 })
        {
            var respuesta = await PruebasHttp.PostJsonAsync(
                client,
                "/api/comandas",
                new
                {
                    tipoPedido = "PARA_AQUI",
                    nombreCliente = "Cliente",
                    cantidadPlatos = invalida,
                    lineas = new[] { new { productoId = catalogo.ProductoA, cantidad = 1 } },
                },
                Guid.NewGuid().ToString());
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        var clave = Guid.NewGuid().ToString();
        var (primera, original) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            clave,
            cantidad: 1,
            cantidadPlatos: 2);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.NotNull(original);
        Assert.Equal(2, original!.CantidadPlatos);
        Assert.Equal(2000, original.TotalCentavos);

        var (repetida, reutilizada) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            clave,
            cantidad: 1,
            cantidadPlatos: 2);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.NotNull(reutilizada);
        Assert.True(reutilizada!.Reutilizada);
        Assert.Equal(original.Id, reutilizada.Id);
        Assert.Equal(2, reutilizada.CantidadPlatos);

        var (conflicto, _) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            clave,
            cantidad: 1,
            cantidadPlatos: 3);
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(2, await db.Comandas.CountAsync());
    }
}
