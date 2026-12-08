using Comedor.Api.Data;
using Comedor.Api.Entities;
using Comedor.Printing;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

/// <summary>
/// Al iniciar la API, los trabajos que quedaron EN_PROCESO o ENVIADO sin resultado
/// final pasan a RESULTADO_INCIERTO. Si el spooler confirma que el trabajo sigue en
/// cola sin haberse imprimido, se intenta cancelarlo para evitar una impresión tardía.
/// </summary>
public sealed class PrintRecoveryService
{
    private readonly ComedorDbContext _db;
    private readonly IPrinterTransport _transporte;
    private readonly RelojComedor _reloj;
    private readonly ILogger<PrintRecoveryService> _log;

    public PrintRecoveryService(
        ComedorDbContext db,
        IPrinterTransport transporte,
        RelojComedor reloj,
        ILogger<PrintRecoveryService> log)
    {
        _db = db;
        _transporte = transporte;
        _reloj = reloj;
        _log = log;
    }

    public async Task RecuperarAsync(CancellationToken ct)
    {
        var pendientesDeResolver = await _db.TrabajosImpresion
            .Where(t => t.Estado == EstadoImpresion.EN_PROCESO || t.Estado == EstadoImpresion.ENVIADO)
            .ToListAsync(ct);

        if (pendientesDeResolver.Count == 0)
        {
            return;
        }

        foreach (var trabajo in pendientesDeResolver)
        {
            if (trabajo.Estado == EstadoImpresion.ENVIADO && !string.IsNullOrWhiteSpace(trabajo.IdTransporte))
            {
                await IntentarCancelarSiNoEmpezoAsync(trabajo, ct);
            }

            trabajo.Estado = EstadoImpresion.RESULTADO_INCIERTO;
            trabajo.FechaResultado = _reloj.AhoraUtc.UtcDateTime;
            trabajo.MensajeError =
                "La API se reinició con este trabajo en curso. Revise la impresora y el ticket físico antes de reimprimir.";
        }

        await _db.SaveChangesAsync(ct);
        _log.LogWarning(
            "Se marcaron {Cantidad} trabajos de impresión como RESULTADO_INCIERTO por reinicio de la API.",
            pendientesDeResolver.Count);
    }

    private async Task IntentarCancelarSiNoEmpezoAsync(TrabajoImpresion trabajo, CancellationToken ct)
    {
        try
        {
            var estado = await _transporte.GetJobStatusAsync(trabajo.IdTransporte!, ct);
            if (!estado.Existe || estado.Fase != TransportJobPhase.EnCola || estado.TieneBanderaDeProblema)
            {
                _log.LogInformation(
                    "El trabajo {TrabajoId} del spooler no está en cola limpia (existe: {Existe}, fase: {Fase}); no se cancela.",
                    trabajo.Id,
                    estado.Existe,
                    estado.Fase);
                return;
            }

            var cancelado = await _transporte.TryCancelJobAsync(trabajo.IdTransporte!, ct);
            _log.LogInformation(
                "Cancelación best-effort del trabajo {TrabajoId} en el spooler: {Resultado}.",
                trabajo.Id,
                cancelado ? "aceptada" : "no aceptada");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning(
                ex,
                "No se pudo consultar ni cancelar el trabajo {TrabajoId} al recuperar la API.",
                trabajo.Id);
        }
    }
}
