using System.Globalization;
using Comedor.Api.Data;
using Comedor.Api.Entities;
using Comedor.Printing;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

/// <summary>
/// Procesa un trabajo de impresión persistente de principio a fin. Es la única
/// pieza que combina la base de datos con el monitor de impresión de la Fase 1.
/// </summary>
public sealed class PrintJobProcessor
{
    private readonly ComedorDbContext _db;
    private readonly PrintJobMonitor _monitor;
    private readonly TicketRenderer _renderer;
    private readonly ReporteService _reportes;
    private readonly CreditosService _creditos;
    private readonly RelojComedor _reloj;
    private readonly PrintSubmissionGate _puerta;
    private readonly ILogger<PrintJobProcessor> _log;

    public PrintJobProcessor(
        ComedorDbContext db,
        PrintJobMonitor monitor,
        TicketRenderer renderer,
        ReporteService reportes,
        CreditosService creditos,
        RelojComedor reloj,
        PrintSubmissionGate puerta,
        ILogger<PrintJobProcessor> log)
    {
        _db = db;
        _monitor = monitor;
        _renderer = renderer;
        _reportes = reportes;
        _creditos = creditos;
        _reloj = reloj;
        _puerta = puerta;
        _log = log;
    }

    public async Task ProcesarAsync(Guid trabajoId, CancellationToken ct)
    {
        var trabajo = await _db.TrabajosImpresion
            .Include(t => t.Comanda)
            .ThenInclude(c => c!.Detalles)
            .SingleOrDefaultAsync(t => t.Id == trabajoId, ct);

        if (trabajo is null || trabajo.Estado != EstadoImpresion.PENDIENTE)
        {
            return;
        }

        trabajo.Estado = EstadoImpresion.EN_PROCESO;
        trabajo.FechaEnvio = _reloj.AhoraUtc.UtcDateTime;
        await _db.SaveChangesAsync(ct);

        byte[] datos;
        string nombreDocumento;
        try
        {
            (datos, nombreDocumento) = await RenderizarAsync(trabajo, ct);
        }
        catch (Exception ex)
        {
            trabajo.Estado = EstadoImpresion.ERROR;
            trabajo.FechaResultado = _reloj.AhoraUtc.UtcDateTime;
            trabajo.MensajeError = $"No se pudo generar el ticket: {ex.Message}";
            await _db.SaveChangesAsync(ct);
            _log.LogError(ex, "No se pudo renderizar el trabajo de impresión {TrabajoId}.", trabajo.Id);
            return;
        }

        PrintSubmissionResult envio;
        await _puerta.EsperarAsync(ct);
        try
        {
            envio = await _monitor.EnviarConReintentosAsync(datos, nombreDocumento, ct);
        }
        finally
        {
            _puerta.Liberar();
        }

        if (!envio.Exito)
        {
            trabajo.FechaResultado = _reloj.AhoraUtc.UtcDateTime;
            trabajo.IdTransporte = envio.IdTransporte;
            trabajo.MensajeError = envio.Mensaje;

            if (envio.Resultado.FalloAntesDeCrearElTrabajo)
            {
                trabajo.Estado = EstadoImpresion.ERROR;
                _log.LogError(
                    "El trabajo {TrabajoId} no se pudo crear en el spooler: {Mensaje}",
                    trabajo.Id,
                    envio.Mensaje);
            }
            else
            {
                // Pudo haberse creado o impreso parcialmente: no se declara error.
                trabajo.Estado = EstadoImpresion.RESULTADO_INCIERTO;
                _log.LogWarning(
                    "El trabajo {TrabajoId} falló después de crear el job del spooler: {Mensaje}",
                    trabajo.Id,
                    envio.Mensaje);
            }

            await _db.SaveChangesAsync(ct);
            return;
        }

        trabajo.Estado = EstadoImpresion.ENVIADO;
        trabajo.IdTransporte = envio.IdTransporte;
        await _db.SaveChangesAsync(ct);

        _log.LogInformation(
            "Trabajo {TrabajoId} aceptado por el spooler como {IdTransporte}; iniciando seguimiento.",
            trabajo.Id,
            envio.IdTransporte);

        PrintJobResult resultado;
        try
        {
            resultado = await _monitor.SeguirAsync(envio.IdTransporte!, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            trabajo.Estado = EstadoImpresion.RESULTADO_INCIERTO;
            trabajo.FechaResultado = _reloj.AhoraUtc.UtcDateTime;
            trabajo.MensajeError =
                $"No se pudo seguir el trabajo {envio.IdTransporte}: {ex.Message}. Revise la impresora antes de reimprimir.";
            await _db.SaveChangesAsync(ct);
            _log.LogError(ex, "Error al seguir el trabajo {TrabajoId}.", trabajo.Id);
            return;
        }

        trabajo.Estado = resultado.Veredicto switch
        {
            PrintJobVerdict.Verificado => EstadoImpresion.VERIFICADO,
            PrintJobVerdict.Error => EstadoImpresion.ERROR,
            _ => EstadoImpresion.RESULTADO_INCIERTO,
        };
        trabajo.FechaResultado = _reloj.AhoraUtc.UtcDateTime;
        trabajo.MensajeError = resultado.Veredicto == PrintJobVerdict.Verificado
            ? null
            : resultado.Mensaje;

        await _db.SaveChangesAsync(ct);

        _log.LogInformation(
            "Trabajo {TrabajoId} terminó como {Estado}: {Mensaje}",
            trabajo.Id,
            trabajo.Estado,
            resultado.Mensaje);
    }

    private async Task<(byte[] Datos, string NombreDocumento)> RenderizarAsync(
        TrabajoImpresion trabajo,
        CancellationToken ct)
    {
        if (trabajo.TipoImpresion == TipoImpresion.COMPROBANTE_CREDITO)
        {
            if (trabajo.ClienteCreditoId is not int clienteCreditoId)
            {
                throw new InvalidOperationException("El comprobante de crédito no tiene un cliente asociado.");
            }

            var modeloCredito = await _creditos.CrearComprobanteModeloAsync(
                clienteCreditoId,
                trabajo.FechaCreacion,
                ct);
            if (modeloCredito is null)
            {
                throw new InvalidOperationException("El cliente del comprobante de crédito no existe.");
            }

            return (
                _renderer.TicketComprobanteCredito(modeloCredito),
                $"Comprobante credito {modeloCredito.NombreCliente}");
        }

        if (trabajo.TipoImpresion == TipoImpresion.REPORTE_DIARIO)
        {
            if (string.IsNullOrWhiteSpace(trabajo.FechaReporte))
            {
                throw new InvalidOperationException("El trabajo de reporte no tiene fecha de reporte.");
            }

            var reporte = await _reportes.ObtenerAsync(trabajo.FechaReporte, ct);
            var fecha = RelojComedor.ParsearFecha(trabajo.FechaReporte);
            var modeloReporte = TicketModeloBuilder.CrearReporte(reporte, fecha);

            return (_renderer.TicketReporteDiario(modeloReporte), $"Reporte {trabajo.FechaReporte}");
        }

        if (trabajo.Comanda is null)
        {
            throw new InvalidOperationException("El trabajo de comanda no tiene una comanda asociada.");
        }

        var comanda = trabajo.Comanda;
        if (trabajo.TipoImpresion == TipoImpresion.ADICION)
        {
            var modeloAdicion = TicketModeloBuilder.CrearAdicion(comanda, trabajo, _reloj);
            var nombreAdicion =
                $"Adicion {trabajo.NumeroRonda} Comanda {comanda.NumeroDiario:000} {comanda.FechaOperativa}";
            return (_renderer.TicketCocina(modeloAdicion), nombreAdicion);
        }

        var modelo = TicketModeloBuilder.CrearComanda(
            comanda,
            _reloj,
            reimpresion: trabajo.TipoImpresion == TipoImpresion.REIMPRESION);

        var prefijo = trabajo.TipoImpresion == TipoImpresion.REIMPRESION ? "Reimpresión" : "Comanda";
        var nombre = $"{prefijo} {comanda.NumeroDiario:000} {comanda.FechaOperativa}";

        return (_renderer.TicketCocina(modelo), nombre);
    }
}
