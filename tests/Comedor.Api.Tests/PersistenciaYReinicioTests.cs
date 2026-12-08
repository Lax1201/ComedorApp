using System.Net.Http.Json;
using Comedor.Api.DTOs;

namespace Comedor.Api.Tests;

public sealed class PersistenciaYReinicioTests
{
    [Fact]
    public async Task Reinicio_ConservaComandasRegistradas()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "comedor-api-tests", Guid.NewGuid().ToString("N"));
        Guid comandaId;
        string fechaOperativa;
        int numeroDiario;

        var factory1 = new ComedorApiFactory(dataDir, eliminarAlFinal: false);
        using (var client1 = factory1.CreateClient())
        {
            var catalogo = await factory1.SembrarCatalogoAsync();
            var (_, comanda) = await PruebasHttp.CrearComandaAsync(
                client1,
                catalogo.ProductoA,
                Guid.NewGuid().ToString(),
                cantidad: 2);

            Assert.NotNull(comanda);
            comandaId = comanda!.Id;
            fechaOperativa = comanda.FechaOperativa;
            numeroDiario = comanda.NumeroDiario;
        }

        factory1.Dispose();

        using var factory2 = new ComedorApiFactory(dataDir);
        using var client2 = factory2.CreateClient();

        var recuperada = await client2.GetFromJsonAsync<ComandaDetalleDto>(
            $"/api/comandas/por-numero/{fechaOperativa}/{numeroDiario}",
            PruebasHttp.Json);

        Assert.NotNull(recuperada);
        Assert.Equal(comandaId, recuperada!.Resumen.Id);
        Assert.Equal(2, recuperada.Lineas.Single().Cantidad);
    }
}
