using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class ReportesApiTests
{
    [Fact]
    public async Task ReporteDiario_CoincideConLaSumaDeLasComandas()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, primera) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            segundoProductoId: catalogo.ProductoC,
            segundaCantidad: 1);
        var (_, segunda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoB,
            Guid.NewGuid().ToString(),
            cantidad: 1);

        Assert.NotNull(primera);
        Assert.NotNull(segunda);

        var fecha = primera!.FechaOperativa;
        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={fecha}",
            PruebasHttp.Json);

        Assert.NotNull(reporte);
        Assert.Equal(2, reporte!.CantidadOrdenes);
        Assert.Equal(5000, reporte.TotalCentavos);
        Assert.Equal(3, reporte.Productos.Count);

        var lineaA = Assert.Single(reporte.Productos, l => l.ProductoId == catalogo.ProductoA);
        Assert.Equal(2, lineaA.Cantidad);
        Assert.Equal(1000, lineaA.PrecioUnitarioCentavos);
        Assert.Equal(2000, lineaA.SubtotalCentavos);

        var lineaC = Assert.Single(reporte.Productos, l => l.ProductoId == catalogo.ProductoC);
        Assert.Equal(1, lineaC.Cantidad);
        Assert.Equal(500, lineaC.SubtotalCentavos);

        var lineaB = Assert.Single(reporte.Productos, l => l.ProductoId == catalogo.ProductoB);
        Assert.Equal(2500, lineaB.SubtotalCentavos);

        Assert.Equal(
            reporte.Productos.Sum(l => l.SubtotalCentavos),
            reporte.TotalCentavos);
    }

    [Fact]
    public async Task ImprimirReporte_CreaTrabajoSinComandaYNoCreaOrdenes()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2);
        Assert.NotNull(comanda);

        var fecha = comanda!.FechaOperativa;
        var respuesta = await client.PostAsync(
            $"/api/reportes/ventas-diarias/imprimir?fecha={fecha}",
            null);
        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);

        var solicitud = await respuesta.Content.ReadFromJsonAsync<ReporteImpresionRespuesta>(PruebasHttp.Json);
        Assert.NotNull(solicitud);
        Assert.Equal(fecha, solicitud!.FechaOperativa);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            Assert.Equal(1, await db.Comandas.CountAsync());

            var trabajo = await db.TrabajosImpresion.SingleAsync(t => t.Id == solicitud.IdTrabajo);
            Assert.Null(trabajo.ComandaId);
            Assert.Equal(TipoImpresion.REPORTE_DIARIO, trabajo.TipoImpresion);
            Assert.Equal(fecha, trabajo.FechaReporte);
            Assert.Equal(1, trabajo.NumeroIntento);
        }

        TrabajoImpresion? final = null;
        for (var intento = 0; intento < 100; intento++)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            final = await db.TrabajosImpresion
                .AsNoTracking()
                .SingleAsync(t => t.Id == solicitud.IdTrabajo);

            if (final.Estado is EstadoImpresion.VERIFICADO or EstadoImpresion.ERROR or EstadoImpresion.RESULTADO_INCIERTO)
            {
                break;
            }

            await Task.Delay(100);
        }

        Assert.NotNull(final);
        Assert.Equal(EstadoImpresion.VERIFICADO, final!.Estado);
        Assert.Equal(1, await factory.CrearDbContext().Comandas.CountAsync());
    }

    [Fact]
    public async Task Reporte_Vacio_DevuelveCeros()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        _ = await factory.SembrarCatalogoAsync();

        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            "/api/reportes/ventas-diarias?fecha=2020-01-01",
            PruebasHttp.Json);

        Assert.NotNull(reporte);
        Assert.Equal(0, reporte!.CantidadOrdenes);
        Assert.Equal(0, reporte.TotalCentavos);
        Assert.Empty(reporte.Productos);
    }
}
