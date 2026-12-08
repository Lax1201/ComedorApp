using System.Net;
using Comedor.Printing;
using Comedor.Printing.Transports;

namespace Comedor.Api.Tests;

public sealed class PrintQueueFakeTests
{
    private static async Task<(HttpClient Cliente, ComedorApiFactory Factory, CatalogoPrueba Catalogo)> PrepararAsync(
        FakeTransport fake)
    {
        var factory = new ComedorApiFactory(crearTransporte: _ => fake);
        var cliente = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        return (cliente, factory, catalogo);
    }

    [Fact]
    public async Task Cola_Exito_DejaTrabajoVerificado()
    {
        var fake = new FakeTransport();
        var (cliente, factory, catalogo) = await PrepararAsync(fake);
        using (factory)
        using (cliente)
        {
            var (respuesta, comanda) = await PruebasHttp.CrearComandaAsync(
                cliente,
                catalogo.ProductoA,
                Guid.NewGuid().ToString());

            Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
            var final = await PruebasHttp.EsperarEstadoImpresionAsync(cliente, comanda!.Id, "VERIFICADO");
            Assert.Equal("VERIFICADO", final.Resumen.EstadoImpresion);
            Assert.Equal(1, fake.EnviosRealizados);
        }
    }

    [Fact]
    public async Task Cola_FalloAntesDeCrearJob_DejaError()
    {
        var fake = new FakeTransport().ProgramarEnvio(
            TransportSubmitResult.FalloAntesDeCrear("sin spooler"),
            TransportSubmitResult.FalloAntesDeCrear("sin spooler"),
            TransportSubmitResult.FalloAntesDeCrear("sin spooler"));
        var (cliente, factory, catalogo) = await PrepararAsync(fake);
        using (factory)
        using (cliente)
        {
            var (_, comanda) = await PruebasHttp.CrearComandaAsync(
                cliente,
                catalogo.ProductoA,
                Guid.NewGuid().ToString());

            var final = await PruebasHttp.EsperarEstadoImpresionAsync(cliente, comanda!.Id, "ERROR");
            Assert.Equal("ERROR", final.Resumen.EstadoImpresion);
            Assert.Contains("sin spooler", final.Trabajos[0].MensajeError);
            Assert.Equal(3, fake.EnviosRealizados);
        }
    }

    [Fact]
    public async Task Cola_FalloDespuesDeCrearJob_DejaResultadoIncierto()
    {
        var fake = new FakeTransport().ProgramarEnvio(
            TransportSubmitResult.FalloTrasCrear("job-9", "falló la escritura"));
        var (cliente, factory, catalogo) = await PrepararAsync(fake);
        using (factory)
        using (cliente)
        {
            var (_, comanda) = await PruebasHttp.CrearComandaAsync(
                cliente,
                catalogo.ProductoA,
                Guid.NewGuid().ToString());

            var final = await PruebasHttp.EsperarEstadoImpresionAsync(cliente, comanda!.Id, "RESULTADO_INCIERTO");
            Assert.Equal("RESULTADO_INCIERTO", final.Resumen.EstadoImpresion);
            Assert.Equal("job-9", final.Trabajos[0].IdTransporte);
        }
    }

    [Fact]
    public async Task Cola_ErrorDuranteImpresion_DejaResultadoIncierto()
    {
        var fake = new FakeTransport().ProgramarEstadoTrabajo(
            new TransportJobStatus { Existe = true, Fase = TransportJobPhase.EnCola, RawFlags = 0x8 },
            new TransportJobStatus
            {
                Existe = true,
                Fase = TransportJobPhase.Imprimiendo,
                Error = true,
                RawFlags = 0x12,
            });
        var (cliente, factory, catalogo) = await PrepararAsync(fake);
        using (factory)
        using (cliente)
        {
            var (_, comanda) = await PruebasHttp.CrearComandaAsync(
                cliente,
                catalogo.ProductoA,
                Guid.NewGuid().ToString());

            var final = await PruebasHttp.EsperarEstadoImpresionAsync(cliente, comanda!.Id, "RESULTADO_INCIERTO");
            Assert.Equal("RESULTADO_INCIERTO", final.Resumen.EstadoImpresion);
        }
    }

    [Fact]
    public async Task Cola_VenceElTiempoEnColaYCancela_DejaError()
    {
        var cancelado = false;
        var fake = new FakeTransport
        {
            AlConsultarTrabajo = (_, _) => cancelado
                ? TransportJobStatus.Ausente
                : new TransportJobStatus { Existe = true, Fase = TransportJobPhase.EnCola },
            AlCancelar = (_, _) =>
            {
                cancelado = true;
                return true;
            },
        };

        var (cliente, factory, catalogo) = await PrepararAsync(fake);
        using (factory)
        using (cliente)
        {
            var (_, comanda) = await PruebasHttp.CrearComandaAsync(
                cliente,
                catalogo.ProductoA,
                Guid.NewGuid().ToString());

            var final = await PruebasHttp.EsperarEstadoImpresionAsync(cliente, comanda!.Id, "ERROR");
            Assert.Equal("ERROR", final.Resumen.EstadoImpresion);
            Assert.True(fake.Cancelaciones >= 1);
        }
    }
}
