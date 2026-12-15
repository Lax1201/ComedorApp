using System.Net;
using System.Net.Http.Json;
using Comedor.Api.DTOs;

namespace Comedor.Api.Tests;

public sealed class VistaPreviaTicketTests
{
    [Fact]
    public async Task VistaPrevia_MuestraTicketDeComandaYReporteSinImpresora()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (respuesta, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoConOpciones,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            tipo: "PARA_LLEVAR",
            observaciones: "Revuelto",
            cantidadPlatos: 3);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(comanda);

        var vistaComanda = await client.GetFromJsonAsync<TicketPreviewDto>(
            $"/api/impresion/comanda/{comanda!.Id}/vista-previa",
            PruebasHttp.Json);
        Assert.NotNull(vistaComanda);
        Assert.Equal(comanda.Id, vistaComanda!.ComandaId);
        Assert.Contains("Comanda 001", vistaComanda.Titulo);
        Assert.Contains("COMANDA 001", vistaComanda.Texto);
        Assert.Contains("PARA LLEVAR", vistaComanda.Texto);
        Assert.Contains("*** 3 PLATOS IGUALES ***", vistaComanda.Texto);
        Assert.Contains("Cada plato:", vistaComanda.Texto);
        Assert.Contains("2 x Producto con opciones", vistaComanda.Texto);
        Assert.Contains("- Revuelto", vistaComanda.Texto);
        Assert.Contains("Empaque (3 x C$ 5.00): C$ 15.00", vistaComanda.Texto);
        Assert.Contains("TOTAL C$ 123.00", vistaComanda.Texto);

        var vistaReporte = await client.GetFromJsonAsync<TicketPreviewDto>(
            $"/api/impresion/reporte/{comanda.FechaOperativa}/vista-previa",
            PruebasHttp.Json);
        Assert.NotNull(vistaReporte);
        Assert.Null(vistaReporte!.ComandaId);
        Assert.Contains("Reporte diario", vistaReporte.Titulo);
        Assert.Contains("REPORTE DE VENTAS", vistaReporte.Texto);
        Assert.Contains("Producto con opciones", vistaReporte.Texto);
        Assert.Contains("Empaque para llevar", vistaReporte.Texto);
        Assert.Contains("3 x C$ 5.00 c/u", vistaReporte.Texto);
        Assert.Contains("C$ 15.00", vistaReporte.Texto);
        Assert.Contains("TOTAL GENERAL", vistaReporte.Texto);
        Assert.Contains("C$ 123.00", vistaReporte.Texto);

        var inexistente = await client.GetAsync($"/api/impresion/comanda/{Guid.NewGuid()}/vista-previa");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        var fechaInvalida = await client.GetAsync("/api/impresion/reporte/2026-99-99/vista-previa");
        Assert.Equal(HttpStatusCode.BadRequest, fechaInvalida.StatusCode);

        await PruebasHttp.EsperarEstadoImpresionAsync(client, comanda.Id, "VERIFICADO");
    }
}
