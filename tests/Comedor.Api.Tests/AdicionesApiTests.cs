using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class AdicionesApiTests
{
    [Fact]
    public async Task AdicionParaLlevar_ActualizaTotalSinCobrarEmpaqueYImprimeSoloLaRonda()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, original) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_LLEVAR");
        Assert.NotNull(original);
        Assert.Equal(2500, original!.TotalCentavos);
        Assert.Equal(500, original.CargoEmpaqueCentavos);

        var clave = Guid.NewGuid().ToString();
        var (respuesta, adicion) = await PruebasHttp.CrearAdicionAsync(
            client,
            original.Id,
            clave,
            catalogo.ProductoB,
            cantidad: 1);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(adicion);
        Assert.Equal(2, adicion!.NumeroRonda);
        Assert.Equal(2500, adicion.SubtotalCentavos);
        Assert.Equal(5000, adicion.Comanda.TotalCentavos);
        Assert.Equal(500, adicion.Comanda.CargoEmpaqueCentavos);
        Assert.NotEqual(Guid.Empty, adicion.TrabajoImpresionId);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{original.Id}",
            PruebasHttp.Json);
        Assert.NotNull(detalle);
        Assert.Equal(5000, detalle!.Resumen.TotalCentavos);
        Assert.Equal(500, detalle.Resumen.CargoEmpaqueCentavos);
        Assert.Equal(2, detalle.Lineas.Count);

        var lineaOriginal = Assert.Single(detalle.Lineas, l => l.ProductoId == catalogo.ProductoA);
        Assert.Equal(1, lineaOriginal.NumeroRonda);
        Assert.Equal(2, lineaOriginal.Cantidad);
        Assert.Equal(2000, lineaOriginal.SubtotalCentavos);

        var lineaNueva = Assert.Single(detalle.Lineas, l => l.ProductoId == catalogo.ProductoB);
        Assert.Equal(2, lineaNueva.NumeroRonda);
        Assert.Equal(1, lineaNueva.Cantidad);
        Assert.Equal(2500, lineaNueva.SubtotalCentavos);

        var trabajoAdicion = Assert.Single(detalle.Trabajos, t => t.TipoImpresion == "ADICION");
        Assert.Equal(2, trabajoAdicion.NumeroRonda);
        Assert.Equal(2, trabajoAdicion.NumeroIntento);
        Assert.Equal(adicion.TrabajoImpresionId, trabajoAdicion.Id);

        var trabajoOriginal = Assert.Single(detalle.Trabajos, t => t.TipoImpresion == "ORIGINAL");
        Assert.Equal(1, trabajoOriginal.NumeroRonda);
        Assert.Equal(1, trabajoOriginal.NumeroIntento);

        await PruebasHttp.EsperarDetalleAsync(
            client,
            original.Id,
            d => d.Trabajos.Count == 2
                 && d.Trabajos.All(t => t.Estado is "VERIFICADO" or "ERROR" or "RESULTADO_INCIERTO"));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var comanda = await db.Comandas
                .AsNoTracking()
                .Include(c => c.Detalles)
                .Include(c => c.Adiciones)
                .SingleAsync(c => c.Id == original.Id);
            Assert.Equal(5000, comanda.TotalCentavos);
            Assert.Equal(500, comanda.CargoEmpaqueCentavos);
            Assert.Equal(2, comanda.Detalles.Count);
            Assert.Equal(1, comanda.Detalles.Count(d => d.NumeroRonda == 2));
            var guardada = Assert.Single(comanda.Adiciones);
            Assert.Equal(2, guardada.NumeroRonda);
            Assert.Equal(2500, guardada.SubtotalCentavos);
            Assert.Equal(clave, guardada.ClaveIdempotencia);
            Assert.Equal(adicion.TrabajoImpresionId, guardada.TrabajoImpresionId);
        }

        var dumps = Path.Combine(factory.DataDirectory, "dumps");
        var vistas = Directory.GetFiles(dumps, "*.txt")
            .Select(File.ReadAllText)
            .ToArray();
        var ticketAdicion = Assert.Single(
            vistas,
            vista => vista.Contains("ADICIÓN #2", StringComparison.Ordinal));

        Assert.Contains("*** AGREGADO A COMANDA 001 ***", ticketAdicion);
        Assert.Contains("1 x Producto B", ticketAdicion);
        Assert.DoesNotContain("Producto A", ticketAdicion);
        Assert.Contains("Subtotal adición", ticketAdicion);
        Assert.Contains("C$ 25.00", ticketAdicion);
        Assert.Contains("Nuevo total comanda", ticketAdicion);
        Assert.Contains("C$ 50.00", ticketAdicion);
        Assert.Contains("ADICIÓN A COCINA", ticketAdicion);

        var ticketOriginal = vistas
            .Where(vista => !vista.Contains("ADICIÓN A COCINA", StringComparison.Ordinal))
            .Single(vista => vista.Contains("COMANDA 001", StringComparison.Ordinal));
        Assert.Contains("2 x Producto A", ticketOriginal);
        Assert.DoesNotContain("Producto B", ticketOriginal);
    }

    [Fact]
    public async Task Adicion_RechazaComandaPagadaYComandaDeVariosPlatos()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, pagada) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString());
        Assert.NotNull(pagada);
        var pago = await client.PutAsync($"/api/comandas/{pagada!.Id}/pago", null);
        Assert.Equal(HttpStatusCode.OK, pago.StatusCode);

        var (respuestaPagada, adicionPagada) = await PruebasHttp.CrearAdicionAsync(
            client,
            pagada.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoB);
        Assert.Equal(HttpStatusCode.Conflict, respuestaPagada.StatusCode);
        Assert.Null(adicionPagada);

        var (_, variosPlatos) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidadPlatos: 2);
        Assert.NotNull(variosPlatos);

        var (respuestaVarios, adicionVarios) = await PruebasHttp.CrearAdicionAsync(
            client,
            variosPlatos!.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoB);
        Assert.Equal(HttpStatusCode.Conflict, respuestaVarios.StatusCode);
        Assert.Null(adicionVarios);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(2, await db.Comandas.CountAsync());
        Assert.Equal(0, await db.AdicionesComanda.CountAsync());
        Assert.Equal(0, await db.DetalleComandas.CountAsync(d => d.NumeroRonda > 1));
        Assert.Equal(0, await db.TrabajosImpresion.CountAsync(t => t.TipoImpresion == TipoImpresion.ADICION));
    }

    [Fact]
    public async Task Adicion_IdempotenciaMismaClaveYHuella()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString());
        Assert.NotNull(comanda);

        var clave = Guid.NewGuid().ToString();
        var (primera, original) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda!.Id,
            clave,
            catalogo.ProductoB,
            cantidad: 1);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.NotNull(original);
        Assert.False(original!.Reutilizada);

        var (repetida, reutilizada) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda.Id,
            clave,
            catalogo.ProductoB,
            cantidad: 1);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.NotNull(reutilizada);
        Assert.True(reutilizada!.Reutilizada);
        Assert.Equal(original.Id, reutilizada.Id);
        Assert.Equal(original.TrabajoImpresionId, reutilizada.TrabajoImpresionId);
        Assert.Equal(2, reutilizada.NumeroRonda);
        Assert.Equal(3500, reutilizada.Comanda.TotalCentavos);

        var (conflicto, _) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda.Id,
            clave,
            catalogo.ProductoC,
            cantidad: 2);
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await db.AdicionesComanda.CountAsync(a => a.ComandaId == comanda.Id));
        Assert.Equal(2, await db.DetalleComandas.CountAsync(d => d.ComandaId == comanda.Id));
        Assert.Equal(2, await db.TrabajosImpresion.CountAsync(t => t.ComandaId == comanda.Id));
    }

    [Fact]
    public async Task Adicion_ValidaOpcionesPreparacion()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString());
        Assert.NotNull(comanda);

        var (sinOpcion, _) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda!.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoConOpciones);
        Assert.Equal(HttpStatusCode.BadRequest, sinOpcion.StatusCode);

        var (invalida, _) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoConOpciones,
            observaciones: "Frito");
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);

        var (valida, adicion) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoConOpciones,
            observaciones: "revuelto");
        Assert.Equal(HttpStatusCode.Created, valida.StatusCode);
        Assert.NotNull(adicion);
        Assert.Equal(2800, adicion!.Comanda.TotalCentavos);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{comanda.Id}",
            PruebasHttp.Json);
        Assert.NotNull(detalle);
        var agregada = Assert.Single(detalle!.Lineas, l => l.ProductoId == catalogo.ProductoConOpciones);
        Assert.Equal(2, agregada.NumeroRonda);
        Assert.Equal("Revuelto", agregada.Observaciones);
        Assert.Equal(1800, agregada.SubtotalCentavos);
    }

    [Fact]
    public async Task ReporteDiario_IncluyeAdicionesYMantieneCuadre()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 1,
            tipo: "PARA_LLEVAR");
        Assert.NotNull(comanda);

        var (respuesta, adicion) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda!.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoB,
            cantidad: 2);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(adicion);
        Assert.Equal(6500, adicion!.Comanda.TotalCentavos);

        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={comanda.FechaOperativa}",
            PruebasHttp.Json);
        Assert.NotNull(reporte);
        Assert.Equal(1, reporte!.CantidadOrdenes);
        Assert.Equal(6500, reporte.TotalCentavos);

        var lineaA = Assert.Single(reporte.Productos, l => l.ProductoId == catalogo.ProductoA);
        Assert.Equal(1, lineaA.Cantidad);
        Assert.Equal(1000, lineaA.SubtotalCentavos);

        var lineaB = Assert.Single(reporte.Productos, l => l.ProductoId == catalogo.ProductoB);
        Assert.Equal(2, lineaB.Cantidad);
        Assert.Equal(5000, lineaB.SubtotalCentavos);

        var empaque = Assert.Single(reporte.Productos, l => l.NombreProducto == "Empaque para llevar");
        Assert.Equal(1, empaque.Cantidad);
        Assert.Equal(500, empaque.SubtotalCentavos);

        Assert.Equal(
            reporte.TotalCentavos,
            reporte.Productos.Sum(l => l.SubtotalCentavos));
    }
}
