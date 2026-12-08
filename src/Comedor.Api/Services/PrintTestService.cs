using Comedor.Api.DTOs;
using Comedor.Printing;

namespace Comedor.Api.Services;

public static class TiposPruebaImpresion
{
    public const string Texto = "texto";
    public const string Acentos = "acentos";
    public const string Ancho = "ancho";
    public const string Formato = "formato";
    public const string Corte = "corte";
    public const string Ticket = "ticket";
    public const string Reimpresion = "reimpresion";

    public static readonly string[] Validos =
    [
        Texto,
        Acentos,
        Ancho,
        Formato,
        Corte,
        Ticket,
        Reimpresion,
    ];
}

public static class EstadosPruebaImpresion
{
    public const string Enviado = "ENVIADO";
    public const string Verificado = "VERIFICADO";
    public const string Error = "ERROR";
    public const string ResultadoIncierto = "RESULTADO_INCIERTO";
}

public sealed record ResultadoEnvioPrueba(
    bool Exito,
    PruebaImpresionRespuesta? Prueba,
    string? MensajeError,
    string? IdTransporte,
    bool FalloAntesDeCrearElTrabajo,
    int Intentos);

internal sealed class PruebaImpresion
{
    public required Guid Id { get; init; }

    public required string Tipo { get; init; }

    public string Estado { get; set; } = EstadosPruebaImpresion.Enviado;

    public string? IdTransporte { get; set; }

    public string? Mensaje { get; set; }

    public List<string> Observaciones { get; } = [];

    public required DateTimeOffset FechaCreacion { get; init; }

    public DateTimeOffset FechaActualizacion { get; set; }
}

/// <summary>
/// Registro en memoria de las últimas 50 pruebas y coordinación secuencial de envíos.
/// No hay base de datos en la Fase 1.
/// </summary>
public sealed class PrintTestService
{
    private const int MaximoPruebasEnMemoria = 50;

    private readonly IPrinterTransport _transporte;
    private readonly PrintJobMonitor _monitor;
    private readonly TicketRenderer _renderer;
    private readonly PrintingOptions _opciones;
    private readonly ILogger<PrintTestService> _log;
    private readonly IHostApplicationLifetime _vida;
    private readonly PrintSubmissionGate _puerta;
    private readonly object _candado = new();
    private readonly Dictionary<Guid, PruebaImpresion> _pruebas = new();
    private readonly LinkedList<Guid> _orden = new();

    public PrintTestService(
        IPrinterTransport transporte,
        PrintJobMonitor monitor,
        TicketRenderer renderer,
        PrintingOptions opciones,
        PrintSubmissionGate puerta,
        ILogger<PrintTestService> log,
        IHostApplicationLifetime vida)
    {
        _transporte = transporte;
        _monitor = monitor;
        _renderer = renderer;
        _opciones = opciones;
        _puerta = puerta;
        _log = log;
        _vida = vida;
    }

    public async Task<ResultadoEnvioPrueba> EnviarPruebaAsync(string tipo, CancellationToken ct)
    {
        byte[] datos;
        try
        {
            datos = Renderizar(tipo);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            _log.LogError(ex, "No se pudo generar el payload de la prueba {Tipo}.", tipo);
            return new ResultadoEnvioPrueba(false, null, $"No se pudo generar el ticket: {ex.Message}", null, true, 0);
        }

        PrintSubmissionResult envio;
        await _puerta.EsperarAsync(ct).ConfigureAwait(false);
        try
        {
            _log.LogInformation(
                "Enviando prueba de impresión de tipo {Tipo} por el transporte {Transporte}.",
                tipo,
                _opciones.Transport);

            envio = await _monitor.EnviarConReintentosAsync(
                    datos,
                    $"Prueba {tipo} {DateTime.Now:yyyyMMdd-HHmmss}",
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _puerta.Liberar();
        }

        if (!envio.Exito)
        {
            _log.LogWarning(
                "No se pudo enviar la prueba {Tipo}: {Mensaje} (intentos: {Intentos}, idTransporte: {IdTransporte}).",
                tipo,
                envio.Mensaje,
                envio.Intentos,
                envio.IdTransporte ?? "(ninguno)");

            return new ResultadoEnvioPrueba(
                false,
                null,
                envio.Mensaje,
                envio.IdTransporte,
                envio.Resultado.FalloAntesDeCrearElTrabajo,
                envio.Intentos);
        }

        var prueba = new PruebaImpresion
        {
            Id = Guid.NewGuid(),
            Tipo = tipo,
            Estado = EstadosPruebaImpresion.Enviado,
            IdTransporte = envio.IdTransporte,
            FechaCreacion = DateTimeOffset.Now,
            FechaActualizacion = DateTimeOffset.Now,
        };

        Guardar(prueba);

        _log.LogInformation(
            "Prueba {IdPrueba} de tipo {Tipo} enviada. Trabajo {IdTransporte}, intentos {Intentos}.",
            prueba.Id,
            tipo,
            envio.IdTransporte,
            envio.Intentos);

        // La respuesta debe decir ENVIADO aunque el seguimiento termine muy rápido.
        var vista = TomarVista(prueba.Id)!;

        _ = Task.Run(
            () => SeguirEnSegundoPlanoAsync(prueba.Id, envio.IdTransporte!),
            CancellationToken.None);

        return new ResultadoEnvioPrueba(true, vista, null, envio.IdTransporte, false, envio.Intentos);
    }

    public PruebaImpresionRespuesta? Obtener(Guid idPrueba)
    {
        return TomarVista(idPrueba);
    }

    public int ContarPruebasEnCurso()
    {
        lock (_candado)
        {
            return _pruebas.Values.Count(p => p.Estado == EstadosPruebaImpresion.Enviado);
        }
    }

    private async Task SeguirEnSegundoPlanoAsync(Guid idPrueba, string idTransporte)
    {
        try
        {
            var resultado = await _monitor.SeguirAsync(idTransporte, _vida.ApplicationStopping).ConfigureAwait(false);

            var estado = resultado.Veredicto switch
            {
                PrintJobVerdict.Verificado => EstadosPruebaImpresion.Verificado,
                PrintJobVerdict.Error => EstadosPruebaImpresion.Error,
                _ => EstadosPruebaImpresion.ResultadoIncierto,
            };

            lock (_candado)
            {
                if (!_pruebas.TryGetValue(idPrueba, out var prueba))
                {
                    return;
                }

                prueba.Estado = estado;
                prueba.Mensaje = resultado.Mensaje;
                prueba.Observaciones.Clear();
                prueba.Observaciones.AddRange(resultado.Observaciones);
                prueba.FechaActualizacion = DateTimeOffset.Now;
            }

            _log.LogInformation(
                "Prueba {IdPrueba} terminó con estado {Estado}: {Mensaje}",
                idPrueba,
                estado,
                resultado.Mensaje);
        }
        catch (OperationCanceledException)
        {
            _log.LogInformation(
                "El seguimiento de la prueba {IdPrueba} se interrumpió porque la API se está deteniendo.",
                idPrueba);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Error inesperado al seguir la prueba {IdPrueba}.", idPrueba);

            lock (_candado)
            {
                if (_pruebas.TryGetValue(idPrueba, out var prueba))
                {
                    prueba.Estado = EstadosPruebaImpresion.ResultadoIncierto;
                    prueba.Mensaje = $"Error inesperado al seguir el trabajo: {ex.Message}";
                    prueba.Observaciones.Add("Revise la impresora y la cola antes de reimprimir.");
                    prueba.FechaActualizacion = DateTimeOffset.Now;
                }
            }
        }
    }

    private byte[] Renderizar(string tipo)
    {
        return tipo switch
        {
            TiposPruebaImpresion.Texto => _renderer.PruebaTexto(),
            TiposPruebaImpresion.Acentos => _renderer.PruebaAcentos(),
            TiposPruebaImpresion.Ancho => _renderer.PruebaAncho(),
            TiposPruebaImpresion.Formato => _renderer.PruebaFormato(),
            TiposPruebaImpresion.Corte => _renderer.PruebaCorte(),
            TiposPruebaImpresion.Ticket => _renderer.TicketCocinaEjemplo(),
            TiposPruebaImpresion.Reimpresion => _renderer.ReimpresionEjemplo(),
            _ => throw new ArgumentException(
                $"Tipo de prueba '{tipo}' no válido. Use: {string.Join(", ", TiposPruebaImpresion.Validos)}.",
                nameof(tipo)),
        };
    }

    private void Guardar(PruebaImpresion prueba)
    {
        lock (_candado)
        {
            _pruebas[prueba.Id] = prueba;
            _orden.AddLast(prueba.Id);

            while (_orden.Count > MaximoPruebasEnMemoria)
            {
                var antiguo = _orden.First!.Value;
                _orden.RemoveFirst();
                _pruebas.Remove(antiguo);
            }
        }
    }

    private PruebaImpresionRespuesta? TomarVista(Guid idPrueba)
    {
        lock (_candado)
        {
            if (!_pruebas.TryGetValue(idPrueba, out var prueba))
            {
                return null;
            }

            return new PruebaImpresionRespuesta(
                prueba.Id,
                prueba.Tipo,
                prueba.Estado,
                prueba.IdTransporte,
                prueba.Mensaje,
                prueba.Observaciones.ToArray(),
                prueba.FechaCreacion,
                prueba.FechaActualizacion);
        }
    }
}
