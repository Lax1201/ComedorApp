using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class PreparacionOpcionesTests
{
    [Fact]
    public async Task Comanda_RechazaSiFaltaLaPreparacionYAceptaUnaOpcionValida()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var sinPreparacion = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoConOpciones,
            Guid.NewGuid().ToString(),
            cantidad: 1);
        Assert.Equal(HttpStatusCode.BadRequest, sinPreparacion.Respuesta.StatusCode);

        var preparacionInvalida = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoConOpciones,
            Guid.NewGuid().ToString(),
            cantidad: 1,
            observaciones: "Frito");
        Assert.Equal(HttpStatusCode.BadRequest, preparacionInvalida.Respuesta.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            Assert.Equal(0, await db.Comandas.CountAsync());
            Assert.Equal(0, await db.TrabajosImpresion.CountAsync());
        }

        var valida = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoConOpciones,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            observaciones: "Revuelto");
        Assert.Equal(HttpStatusCode.Created, valida.Respuesta.StatusCode);
        Assert.NotNull(valida.Comanda);

        var detalle = await client.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/{valida.Comanda!.Id}",
            PruebasHttp.Json);

        Assert.NotNull(detalle);
        var linea = Assert.Single(detalle!.Lineas);
        Assert.Equal(2, linea.Cantidad);
        Assert.Equal("Revuelto", linea.Observaciones);
    }
}
