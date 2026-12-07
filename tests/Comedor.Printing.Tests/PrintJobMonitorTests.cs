using Comedor.Printing;
using Comedor.Printing.Transports;

namespace Comedor.Printing.Tests;

public sealed class PrintJobMonitorTests
{
    private static readonly TimeSpan EsperaCero = TimeSpan.Zero;

    private static PrintJobMonitor CrearMonitor(FakeTransport transporte, int timeoutMs = 450)
    {
        return new PrintJobMonitor(
            transporte,
            TimeSpan.FromMilliseconds(timeoutMs),
            TimeSpan.FromMilliseconds(20),
            TimeProvider.System,
            [EsperaCero, EsperaCero],
            intentosConfirmacionCancelacion: 3);
    }

    [Fact]
    public async Task Verificado_CuandoElTrabajoSeCompleta()
    {
        var transporte = new FakeTransport()
            .ProgramarEstadoTrabajo(TestOpciones.Completo());
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.Verificado, resultado.Veredicto);
        Assert.Contains(resultado.Observaciones, o => o.Contains("Completo"));
    }

    [Fact]
    public async Task Verificado_CuandoDesapareceSinErrorYSaludNormal()
    {
        var transporte = new FakeTransport()
            .ProgramarEstadoTrabajo(TestOpciones.EnCola(), TransportJobStatus.Ausente)
            .ProgramarSalud(PrinterHealth.Normal("Todo bien."));
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.Verificado, resultado.Veredicto);
        Assert.Contains("desapareció", resultado.Mensaje);
        Assert.Contains(resultado.Observaciones, o => o.Contains("Salud posterior"));
        Assert.True(transporte.ConsultasSalud >= 1);
    }

    [Fact]
    public async Task Incierto_CuandoDesaparecePeroLaSaludNoEsNormal()
    {
        var transporte = new FakeTransport()
            .ProgramarEstadoTrabajo(TransportJobStatus.Ausente)
            .ProgramarSalud(new PrinterHealth(PrinterHealthState.Offline, "Apagada."));
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.ResultadoIncierto, resultado.Veredicto);
    }

    [Fact]
    public async Task Incierto_CuandoSeVeErrorDuranteLaImpresion()
    {
        var transporte = new FakeTransport()
            .ProgramarEstadoTrabajo(TestOpciones.EnCola(), TestOpciones.Imprimiendo(error: true));
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.ResultadoIncierto, resultado.Veredicto);
        Assert.Contains(resultado.Observaciones, o => o.Contains("Bandera de problema"));
        Assert.Equal(0, transporte.Cancelaciones);
    }

    [Fact]
    public async Task Error_CuandoVenceElTiempoEnColaYSeConfirmaLaCancelacion()
    {
        var cancelado = false;
        var transporte = new FakeTransport
        {
            AlConsultarTrabajo = (_, _) => cancelado ? TransportJobStatus.Ausente : TestOpciones.EnCola(),
            AlCancelar = (_, _) =>
            {
                cancelado = true;
                return true;
            },
        };
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.Error, resultado.Veredicto);
        Assert.True(transporte.Cancelaciones >= 1);
        Assert.Contains(resultado.Observaciones, o => o.Contains("ya no existe"));
    }

    [Fact]
    public async Task Incierto_CuandoNoSeConfirmaLaCancelacion()
    {
        var transporte = new FakeTransport
        {
            AlConsultarTrabajo = (_, _) => TestOpciones.EnCola(),
            AlCancelar = (_, _) => false,
        };
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.ResultadoIncierto, resultado.Veredicto);
        Assert.Contains(resultado.Observaciones, o => o.Contains("No se pudo confirmar"));
    }

    [Fact]
    public async Task Incierto_CuandoVenceElTiempoMientrasSeImprime()
    {
        var transporte = new FakeTransport
        {
            AlConsultarTrabajo = (_, _) => TestOpciones.Imprimiendo(),
        };
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.ResultadoIncierto, resultado.Veredicto);
        Assert.Equal(0, transporte.Cancelaciones);
    }

    [Fact]
    public async Task Incierto_CuandoDesapareceTrasHaberVistoBanderaDeProblema()
    {
        var transporte = new FakeTransport()
            .ProgramarEstadoTrabajo(
                TestOpciones.EnCola(offline: true),
                TestOpciones.EnCola(offline: true),
                TransportJobStatus.Ausente)
            .ProgramarSalud(PrinterHealth.Normal());
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.SeguirAsync("fake-1", CancellationToken.None);

        Assert.Equal(PrintJobVerdict.ResultadoIncierto, resultado.Veredicto);
    }

    [Fact]
    public async Task Envio_ReintentaSoloCuandoFalloAntesDeCrearElTrabajo()
    {
        var transporte = new FakeTransport()
            .ProgramarEnvio(
                TransportSubmitResult.FalloAntesDeCrear("sin spooler"),
                TransportSubmitResult.FalloAntesDeCrear("sin spooler"),
                TransportSubmitResult.Exitoso("job-3"));
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.EnviarConReintentosAsync([1, 2, 3], "Ticket", CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(3, resultado.Intentos);
        Assert.Equal(3, transporte.EnviosRealizados);
    }

    [Fact]
    public async Task Envio_NoReintentaSiElFalloFueDespuesDeCrearElTrabajo()
    {
        var transporte = new FakeTransport()
            .ProgramarEnvio(TransportSubmitResult.FalloTrasCrear("job-9", "falló la escritura"));
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.EnviarConReintentosAsync([1, 2, 3], "Ticket", CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal(1, resultado.Intentos);
        Assert.Equal(1, transporte.EnviosRealizados);
        Assert.Equal("job-9", resultado.IdTransporte);
    }

    [Fact]
    public async Task Envio_SeDetieneTrasAgotarLosTresIntentos()
    {
        var transporte = new FakeTransport()
            .ProgramarEnvio(
                TransportSubmitResult.FalloAntesDeCrear("fallo 1"),
                TransportSubmitResult.FalloAntesDeCrear("fallo 2"),
                TransportSubmitResult.FalloAntesDeCrear("fallo 3"),
                TransportSubmitResult.Exitoso("no-debe-usarse"));
        var monitor = CrearMonitor(transporte);

        var resultado = await monitor.EnviarConReintentosAsync([1], "Ticket", CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal(3, resultado.Intentos);
        Assert.Equal(3, transporte.EnviosRealizados);
    }

    [Fact]
    public async Task TrasLaAceptacion_NoHayReenvioNiReimpresionAutomatica()
    {
        var transporte = new FakeTransport()
            .ProgramarEnvio(TransportSubmitResult.Exitoso("job-1"))
            .ProgramarEstadoTrabajo(TestOpciones.EnCola(), TestOpciones.Imprimiendo(error: true));
        var monitor = CrearMonitor(transporte);

        var envio = await monitor.EnviarConReintentosAsync([1, 2, 3], "Ticket", CancellationToken.None);
        var resultado = await monitor.SeguirAsync(envio.IdTransporte!, CancellationToken.None);

        Assert.True(envio.Exito);
        Assert.Equal(PrintJobVerdict.ResultadoIncierto, resultado.Veredicto);
        Assert.Equal(1, transporte.EnviosRealizados);
    }
}
