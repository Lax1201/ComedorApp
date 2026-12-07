namespace Comedor.Printing;

public enum PrintJobVerdict
{
    Verificado,
    Error,
    ResultadoIncierto,
}

/// <summary>
/// Resultado final del seguimiento de un trabajo. Las observaciones explican
/// qué se vio en el spooler para poder auditar la clasificación.
/// </summary>
public sealed record PrintJobResult(
    PrintJobVerdict Veredicto,
    string Mensaje,
    IReadOnlyList<string> Observaciones);

/// <summary>Resultado del envío con reintentos controlados (solo antes de crear el job).</summary>
public sealed record PrintSubmissionResult(TransportSubmitResult Resultado, int Intentos)
{
    public bool Exito => Resultado.Exito;

    public string? IdTransporte => Resultado.IdTransporte;

    public string Mensaje => Resultado.Mensaje;

    public bool PuedeReintentarse => Resultado.PuedeReintentarse;
}

/// <summary>
/// Clase pura (sin base de datos) que envía al transporte con reintentos seguros y
/// sigue un trabajo según las reglas 5.4 y 5.5 de la especificación:
/// nunca reenvía ni reimprime un trabajo ya aceptado por el spooler.
/// </summary>
public sealed class PrintJobMonitor
{
    public const int MaxIntentosEnvio = 3;

    private static readonly IReadOnlyList<TimeSpan> EsperasPorDefecto =
    [
        TimeSpan.FromMilliseconds(500),
        TimeSpan.FromSeconds(1),
    ];

    private readonly IPrinterTransport _transporte;
    private readonly TimeSpan _tiempoMaximo;
    private readonly TimeSpan _intervaloConsulta;
    private readonly TimeProvider _reloj;
    private readonly IReadOnlyList<TimeSpan> _esperasEntreIntentos;
    private readonly int _intentosConfirmacionCancelacion;

    public PrintJobMonitor(
        IPrinterTransport transporte,
        TimeSpan tiempoMaximo,
        TimeSpan? intervaloConsulta = null,
        TimeProvider? reloj = null,
        IReadOnlyList<TimeSpan>? esperasEntreIntentos = null,
        int intentosConfirmacionCancelacion = 5)
    {
        ArgumentNullException.ThrowIfNull(transporte);

        if (tiempoMaximo <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(tiempoMaximo), "El tiempo máximo debe ser mayor que cero.");
        }

        _transporte = transporte;
        _tiempoMaximo = tiempoMaximo;
        _intervaloConsulta = intervaloConsulta ?? TimeSpan.FromMilliseconds(500);
        if (_intervaloConsulta <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(intervaloConsulta), "El intervalo de consulta debe ser mayor que cero.");
        }

        _reloj = reloj ?? TimeProvider.System;
        _esperasEntreIntentos = esperasEntreIntentos ?? EsperasPorDefecto;
        _intentosConfirmacionCancelacion = Math.Max(1, intentosConfirmacionCancelacion);
    }

    public static PrintJobMonitor DesdeOpciones(IPrinterTransport transporte, PrintingOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        return new PrintJobMonitor(transporte, TimeSpan.FromSeconds(opciones.JobTimeoutSeconds));
    }

    /// <summary>
    /// Envía el documento. Solo reintenta cuando el fallo ocurrió antes de crear el
    /// trabajo en el spooler; tras la aceptación no hay reenvíos automáticos.
    /// </summary>
    public async Task<PrintSubmissionResult> EnviarConReintentosAsync(
        byte[] datos,
        string nombreDocumento,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var intentos = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            intentos++;

            TransportSubmitResult resultado;
            try
            {
                resultado = await _transporte.SubmitAsync(datos, nombreDocumento, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Una excepción inesperada no permite saber si el job se creó:
                // se trata como fallo posterior a la creación para no duplicar.
                resultado = TransportSubmitResult.FalloTrasCrear(
                    null,
                    $"Error inesperado al enviar a la impresora: {ex.Message}");
            }

            if (resultado.Exito || !resultado.PuedeReintentarse || intentos >= MaxIntentosEnvio)
            {
                return new PrintSubmissionResult(resultado, intentos);
            }

            var espera = _esperasEntreIntentos[Math.Min(intentos - 1, _esperasEntreIntentos.Count - 1)];
            await Task.Delay(espera, _reloj, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sigue el trabajo indicado durante <c>JobTimeoutSeconds</c> y devuelve
    /// VERIFICADO, ERROR o RESULTADO_INCIERTO con el detalle observado.
    /// </summary>
    public async Task<PrintJobResult> SeguirAsync(string idTransporte, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idTransporte))
        {
            throw new ArgumentException("El identificador del trabajo del transporte no puede estar vacío.", nameof(idTransporte));
        }

        var observaciones = new List<string>
        {
            $"Seguimiento del trabajo {idTransporte} con tiempo máximo de {_tiempoMaximo.TotalSeconds:0.###} s.",
        };

        var inicio = _reloj.GetUtcNow();
        var vioImpresion = false;
        var vioProblema = false;
        var vioProblemaDuranteImpresion = false;
        var ultimaFase = (TransportJobPhase?)null;

        while (_reloj.GetUtcNow() - inicio < _tiempoMaximo)
        {
            ct.ThrowIfCancellationRequested();

            var (estado, errorConsulta) = await ConsultarTrabajoAsync(idTransporte, ct).ConfigureAwait(false);
            if (errorConsulta is not null)
            {
                observaciones.Add(errorConsulta);
                await Task.Delay(_intervaloConsulta, _reloj, ct).ConfigureAwait(false);
                continue;
            }

            if (estado is null)
            {
                await Task.Delay(_intervaloConsulta, _reloj, ct).ConfigureAwait(false);
                continue;
            }

            if (!estado.Existe)
            {
                return await ClasificarDesaparicionAsync(
                        estado,
                        vioProblema,
                        observaciones,
                        ct)
                    .ConfigureAwait(false);
            }

            if (ultimaFase != estado.Fase)
            {
                observaciones.Add(
                    $"Fase observada: {estado.Fase} (trabajo {estado.RawFlagsHex}, impresora {estado.RawFlagsImpresoraHex}).");
                ultimaFase = estado.Fase;
            }

            if (estado.Fase is TransportJobPhase.Imprimiendo or TransportJobPhase.Impreso or TransportJobPhase.Completo)
            {
                vioImpresion = true;
            }

            if (estado.TieneBanderaDeProblema)
            {
                if (!vioProblema)
                {
                    observaciones.Add(
                        $"Bandera de problema: {DescribirBanderas(estado)} (trabajo {estado.RawFlagsHex}, impresora {estado.RawFlagsImpresoraHex}).");
                }

                vioProblema = true;

                if (vioImpresion)
                {
                    vioProblemaDuranteImpresion = true;
                    return new PrintJobResult(
                        PrintJobVerdict.ResultadoIncierto,
                        "El trabajo comenzó a imprimirse y se observó un error, offline, falta de papel o atasco. " +
                        "No se declara ERROR porque el papel pudo salir parcialmente; revise la impresora antes de reimprimir.",
                        observaciones.ToArray());
                }
            }

            if (estado.Fase is TransportJobPhase.Impreso or TransportJobPhase.Completo)
            {
                if (vioProblemaDuranteImpresion)
                {
                    return new PrintJobResult(
                        PrintJobVerdict.ResultadoIncierto,
                        "El trabajo figura como terminado, pero antes se observó un problema mientras se imprimía. " +
                        "Verifique el ticket físico antes de reimprimir.",
                        observaciones.ToArray());
                }

                return new PrintJobResult(
                    PrintJobVerdict.Verificado,
                    "El spooler informó el trabajo como completado. Esto significa que se entregó a la impresora sin errores detectables; no garantiza que el papel haya llegado a cocina.",
                    observaciones.ToArray());
            }

            await Task.Delay(_intervaloConsulta, _reloj, ct).ConfigureAwait(false);
        }

        return await ClasificarVencimientoAsync(
                idTransporte,
                vioImpresion,
                vioProblema,
                vioProblemaDuranteImpresion,
                observaciones,
                ct)
            .ConfigureAwait(false);
    }

    private async Task<PrintJobResult> ClasificarDesaparicionAsync(
        TransportJobStatus estadoFinal,
        bool vioProblema,
        List<string> observaciones,
        CancellationToken ct)
    {
        var huboProblema = vioProblema || estadoFinal.TieneBanderaDeProblema;
        if (huboProblema)
        {
            observaciones.Add("El trabajo desapareció de la cola después de observarse banderas de problema.");
            return new PrintJobResult(
                PrintJobVerdict.ResultadoIncierto,
                "El trabajo desapareció de la cola, pero antes se observó un error/offline/sin papel/atasco. " +
                "No se puede asegurar que no se haya impreso.",
                observaciones.ToArray());
        }

        var salud = await ConsultarSaludAsync(observaciones, ct).ConfigureAwait(false);
        if (salud.EsNormal)
        {
            observaciones.Add($"Salud posterior de la impresora: OK. {salud.Detalle}");
            return new PrintJobResult(
                PrintJobVerdict.Verificado,
                "El trabajo desapareció de la cola sin banderas de error y la impresora está normal.",
                observaciones.ToArray());
        }

        observaciones.Add(
            $"Salud posterior de la impresora: {salud.Estado} ({salud.RawFlagsHex}). {salud.Detalle}");
        return new PrintJobResult(
            PrintJobVerdict.ResultadoIncierto,
            $"El trabajo desapareció de la cola, pero la impresora no está normal ({salud.Estado}). " +
            "No se puede confirmar que el ticket se haya impreso.",
            observaciones.ToArray());
    }

    private async Task<PrintJobResult> ClasificarVencimientoAsync(
        string idTransporte,
        bool vioImpresion,
        bool vioProblema,
        bool vioProblemaDuranteImpresion,
        List<string> observaciones,
        CancellationToken ct)
    {
        var (estadoFinal, errorFinal) = await ConsultarTrabajoAsync(idTransporte, ct).ConfigureAwait(false);
        if (errorFinal is not null)
        {
            observaciones.Add($"Consulta final fallida: {errorFinal}");
        }

        if (estadoFinal is null)
        {
            // Sin una consulta final exitosa no hay certeza suficiente para cancelar
            // ni para declarar ERROR: pudo empezar a imprimirse en el intervalo.
            return new PrintJobResult(
                PrintJobVerdict.ResultadoIncierto,
                "No se pudo consultar el trabajo en el spooler al vencer el tiempo. " +
                "No se puede asegurar si se imprimió; revise la impresora y la cola antes de reimprimir.",
                observaciones.ToArray());
        }

        if (!estadoFinal.Existe)
        {
            return await ClasificarDesaparicionAsync(estadoFinal, vioProblema, observaciones, ct)
                .ConfigureAwait(false);
        }

        if (estadoFinal.Fase is TransportJobPhase.Impreso or TransportJobPhase.Completo)
        {
            if (vioProblemaDuranteImpresion)
            {
                return new PrintJobResult(
                    PrintJobVerdict.ResultadoIncierto,
                    "Al vencer el tiempo el trabajo figuraba completo, pero se observó un problema durante la impresión.",
                    observaciones.ToArray());
            }

            return new PrintJobResult(
                PrintJobVerdict.Verificado,
                "Al vencer el tiempo de seguimiento el trabajo figuraba completo en el spooler.",
                observaciones.ToArray());
        }

        if (estadoFinal.Fase == TransportJobPhase.Imprimiendo || vioImpresion)
        {
            observaciones.Add("El tiempo venció con el trabajo imprimiéndose o ya iniciado; no se cancela para evitar un corte parcial silencioso.");
            return new PrintJobResult(
                PrintJobVerdict.ResultadoIncierto,
                "Venció el tiempo de seguimiento con el trabajo imprimiéndose o ya iniciado. " +
                "No se declara ERROR ni se reenvía automáticamente; revise la impresora y el ticket físico.",
                observaciones.ToArray());
        }

        if (estadoFinal.Fase == TransportJobPhase.Desconocida)
        {
            return new PrintJobResult(
                PrintJobVerdict.ResultadoIncierto,
                "Al vencer el tiempo no se pudo determinar la fase del trabajo. " +
                "No se intenta cancelar por seguridad; revise la cola antes de reimprimir.",
                observaciones.ToArray());
        }

        var cancelado = await IntentarCancelarAsync(idTransporte, observaciones, ct).ConfigureAwait(false);
        if (!cancelado)
        {
            observaciones.Add("La solicitud de cancelación no fue aceptada; se intentará confirmar igualmente si el trabajo desapareció.");
        }

        for (var intento = 1; intento <= _intentosConfirmacionCancelacion; intento++)
        {
            await Task.Delay(_intervaloConsulta, _reloj, ct).ConfigureAwait(false);

            var (confirmacion, errorConfirmacion) = await ConsultarTrabajoAsync(idTransporte, ct).ConfigureAwait(false);
            if (errorConfirmacion is not null)
            {
                observaciones.Add($"Confirmación {intento}: {errorConfirmacion}");
                continue;
            }

            if (confirmacion is null)
            {
                continue;
            }

            if (!confirmacion.Existe)
            {
                observaciones.Add($"Confirmación {intento}: el trabajo ya no existe en la cola del spooler.");
                return new PrintJobResult(
                    PrintJobVerdict.Error,
                    "El trabajo nunca se observó imprimiéndose, se solicitó cancelarlo y se confirmó que desapareció de la cola. " +
                    "Se puede reintentar (preferiblemente como acción humana).",
                    observaciones.ToArray());
            }

            if (confirmacion.Fase == TransportJobPhase.Imprimiendo)
            {
                observaciones.Add($"Confirmación {intento}: el trabajo empezó a imprimirse al intentar cancelarlo.");
                return new PrintJobResult(
                    PrintJobVerdict.ResultadoIncierto,
                    "El trabajo empezó a imprimirse justo al intentar cancelarlo; no se puede asegurar que no haya salido papel. " +
                    "Revise la impresora antes de reimprimir.",
                    observaciones.ToArray());
            }

            if (confirmacion.Fase is TransportJobPhase.Impreso or TransportJobPhase.Completo)
            {
                observaciones.Add($"Confirmación {intento}: el trabajo figura completo.");
                return new PrintJobResult(
                    PrintJobVerdict.Verificado,
                    "Durante la confirmación de cancelación el spooler informó el trabajo como completado.",
                    observaciones.ToArray());
            }

            if (confirmacion.TieneBanderaDeProblema)
            {
                observaciones.Add(
                    $"Confirmación {intento}: {DescribirBanderas(confirmacion)} " +
                    $"(trabajo {confirmacion.RawFlagsHex}, impresora {confirmacion.RawFlagsImpresoraHex}).");
            }
        }

        observaciones.Add("No se pudo confirmar la desaparición del trabajo de la cola.");
        return new PrintJobResult(
            PrintJobVerdict.ResultadoIncierto,
            "Venció el tiempo de seguimiento y no se pudo confirmar la cancelación del trabajo. " +
            "Puede imprimirse tarde; revise la cola de la impresora antes de reimprimir.",
            observaciones.ToArray());
    }

    private async Task<bool> IntentarCancelarAsync(
        string idTransporte,
        List<string> observaciones,
        CancellationToken ct)
    {
        try
        {
            var cancelado = await _transporte.TryCancelJobAsync(idTransporte, ct).ConfigureAwait(false);
            observaciones.Add(
                cancelado
                    ? "Se solicitó cancelar el trabajo y el transporte aceptó la solicitud."
                    : "El transporte no confirmó la cancelación del trabajo.");
            return cancelado;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            observaciones.Add($"Error al intentar cancelar el trabajo: {ex.Message}");
            return false;
        }
    }

    private async Task<PrinterHealth> ConsultarSaludAsync(List<string> observaciones, CancellationToken ct)
    {
        try
        {
            return await _transporte.GetHealthAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            observaciones.Add($"No se pudo consultar la salud de la impresora: {ex.Message}");
            return new PrinterHealth(PrinterHealthState.NoDisponible, "No se pudo consultar la impresora.");
        }
    }

    private async Task<(TransportJobStatus? Estado, string? Error)> ConsultarTrabajoAsync(
        string idTransporte,
        CancellationToken ct)
    {
        try
        {
            var estado = await _transporte.GetJobStatusAsync(idTransporte, ct).ConfigureAwait(false);
            return (estado, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return (null, "La consulta del trabajo fue cancelada por el transporte.");
        }
        catch (Exception ex)
        {
            return (null, $"No se pudo consultar el trabajo {idTransporte}: {ex.Message}");
        }
    }

    private static string DescribirBanderas(TransportJobStatus estado)
    {
        var banderas = new List<string>();
        if (estado.Error)
        {
            banderas.Add("error");
        }

        if (estado.Offline)
        {
            banderas.Add("offline");
        }

        if (estado.SinPapel)
        {
            banderas.Add("sin papel");
        }

        if (estado.IntervencionUsuario)
        {
            banderas.Add("intervención del usuario");
        }

        if (estado.Atascado)
        {
            banderas.Add("atasco");
        }

        return banderas.Count == 0 ? "ninguna" : string.Join(", ", banderas);
    }
}
