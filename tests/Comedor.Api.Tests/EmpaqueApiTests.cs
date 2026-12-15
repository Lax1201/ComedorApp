using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class EmpaqueApiTests
{
    [Fact]
    public async Task CargoEmpaque_ParaLlevarSuma500YParaAquiEsCero()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (respuestaAqui, aqui) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_AQUI");
        Assert.Equal(HttpStatusCode.Created, respuestaAqui.StatusCode);
        Assert.NotNull(aqui);
        Assert.Equal(0, aqui!.CargoEmpaqueCentavos);
        Assert.Equal(2000, aqui.TotalCentavos);

        var (respuestaLlevar, llevar) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_LLEVAR");
        Assert.Equal(HttpStatusCode.Created, respuestaLlevar.StatusCode);
        Assert.NotNull(llevar);
        Assert.Equal(500, llevar!.CargoEmpaqueCentavos);
        Assert.Equal(2500, llevar.TotalCentavos);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{llevar.Id}",
            PruebasHttp.Json);
        Assert.NotNull(detalle);
        Assert.Equal(500, detalle!.Resumen.CargoEmpaqueCentavos);
        Assert.Equal(2500, detalle.Resumen.TotalCentavos);
        Assert.Equal(2000, detalle.Lineas.Single().SubtotalCentavos);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var guardadas = await db.Comandas
                .AsNoTracking()
                .OrderBy(c => c.NumeroDiario)
                .ToListAsync();
            Assert.Equal(2, guardadas.Count);
            Assert.Equal(0, guardadas[0].CargoEmpaqueCentavos);
            Assert.Equal(2000, guardadas[0].TotalCentavos);
            Assert.Equal(500, guardadas[1].CargoEmpaqueCentavos);
            Assert.Equal(2500, guardadas[1].TotalCentavos);
        }

        await PruebasHttp.EsperarEstadoImpresionAsync(client, aqui.Id, "VERIFICADO");
        await PruebasHttp.EsperarEstadoImpresionAsync(client, llevar.Id, "VERIFICADO");

        var dumps = Path.Combine(factory.DataDirectory, "dumps");
        var vistas = Directory.GetFiles(dumps, "*.txt")
            .Select(File.ReadAllText)
            .ToArray();
        var ticketAqui = Assert.Single(vistas, vista => vista.Contains("COMANDA 001", StringComparison.Ordinal));
        var ticketLlevar = Assert.Single(vistas, vista => vista.Contains("COMANDA 002", StringComparison.Ordinal));

        Assert.DoesNotContain("Empaque para llevar", ticketAqui);
        Assert.Contains("TOTAL C$ 20.00", ticketAqui);
        Assert.Contains("Empaque para llevar: C$ 5.00", ticketLlevar);
        Assert.Contains("TOTAL C$ 25.00", ticketLlevar);
    }

    [Fact]
    public async Task ReporteDiario_IncluyeEmpaqueAgrupadoYCuadraConTotal()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, aqui) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2);
        var (_, llevarB) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoB,
            Guid.NewGuid().ToString(),
            cantidad: 1,
            tipo: "PARA_LLEVAR");
        var (_, llevarC) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoC,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_LLEVAR");
        Assert.NotNull(aqui);
        Assert.NotNull(llevarB);
        Assert.NotNull(llevarC);

        var fecha = aqui!.FechaOperativa;
        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={fecha}",
            PruebasHttp.Json);

        Assert.NotNull(reporte);
        Assert.Equal(3, reporte!.CantidadOrdenes);
        Assert.Equal(6500, reporte.TotalCentavos);
        Assert.Equal(4, reporte.Productos.Count);

        var empaque = Assert.Single(reporte.Productos, linea => linea.NombreProducto == "Empaque para llevar");
        Assert.Equal(0, empaque.ProductoId);
        Assert.Equal(2, empaque.Cantidad);
        Assert.Equal(500, empaque.PrecioUnitarioCentavos);
        Assert.Equal(1000, empaque.SubtotalCentavos);
        Assert.Equal(
            reporte.TotalCentavos,
            reporte.Productos.Sum(linea => linea.SubtotalCentavos));

        var solicitud = await client.PostAsync(
            $"/api/reportes/ventas-diarias/imprimir?fecha={fecha}",
            null);
        Assert.Equal(HttpStatusCode.Accepted, solicitud.StatusCode);
        var respuestaImpresion = await solicitud.Content.ReadFromJsonAsync<ReporteImpresionRespuesta>(PruebasHttp.Json);
        Assert.NotNull(respuestaImpresion);

        var trabajo = await EsperarTrabajoAsync(factory, respuestaImpresion!.IdTrabajo);
        Assert.Equal(EstadoImpresion.VERIFICADO, trabajo.Estado);

        var dumps = Path.Combine(factory.DataDirectory, "dumps");
        var vistaReporte = Directory.GetFiles(dumps, "*.txt")
            .Select(File.ReadAllText)
            .Single(vista => vista.Contains("REPORTE DE VENTAS", StringComparison.Ordinal));

        Assert.Contains("Empaque para llevar", vistaReporte);
        Assert.Contains("2 x C$ 5.00 c/u", vistaReporte);
        Assert.Contains("C$ 10.00", vistaReporte);
        Assert.Contains("TOTAL GENERAL", vistaReporte);
        Assert.Contains("C$ 65.00", vistaReporte);
    }

    private static async Task<TrabajoImpresion> EsperarTrabajoAsync(
        ComedorApiFactory factory,
        Guid trabajoId)
    {
        for (var intento = 0; intento < 200; intento++)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var trabajo = await db.TrabajosImpresion
                .AsNoTracking()
                .SingleAsync(t => t.Id == trabajoId);

            if (trabajo.Estado is EstadoImpresion.VERIFICADO or EstadoImpresion.ERROR or EstadoImpresion.RESULTADO_INCIERTO)
            {
                return trabajo;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"El trabajo de impresión {trabajoId} no terminó a tiempo.");
    }
}
