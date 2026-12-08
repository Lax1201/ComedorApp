using Comedor.Api.Data;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

/// <summary>
/// Cola persistente: procesa un trabajo PENDIENTE a la vez, en orden de creación.
/// No mantiene estado en memoria más allá de la señal de despertar.
/// </summary>
public sealed class PrintQueueService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PrintQueueSignal _signal;
    private readonly ILogger<PrintQueueService> _log;

    public PrintQueueService(
        IServiceScopeFactory scopeFactory,
        PrintQueueSignal signal,
        ILogger<PrintQueueService> log)
    {
        _scopeFactory = scopeFactory;
        _signal = signal;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecuperarTrabajosAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var trabajoId = await ObtenerSiguienteTrabajoAsync(stoppingToken);
                if (trabajoId is null)
                {
                    await _signal.EsperarAsync(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                using var scope = _scopeFactory.CreateScope();
                var procesador = scope.ServiceProvider.GetRequiredService<PrintJobProcessor>();
                await procesador.ProcesarAsync(trabajoId.Value, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Error inesperado en la cola de impresión; se reintentará.");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task RecuperarTrabajosAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var recuperador = scope.ServiceProvider.GetRequiredService<PrintRecoveryService>();
            await recuperador.RecuperarAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "No se pudo ejecutar la recuperación inicial de trabajos de impresión.");
        }
    }

    private async Task<Guid?> ObtenerSiguienteTrabajoAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        return await db.TrabajosImpresion
            .Where(t => t.Estado == EstadoImpresion.PENDIENTE)
            .OrderBy(t => t.FechaCreacion)
            .ThenBy(t => t.NumeroIntento)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefaultAsync(ct);
    }
}
