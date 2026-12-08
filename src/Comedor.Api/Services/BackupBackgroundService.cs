using Comedor.Api.Configuracion;

namespace Comedor.Api.Services;

/// <summary>Ejecuta un respaldo diario a la hora configurada (hora local de la laptop).</summary>
public sealed class BackupBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BackupsOptions _opciones;
    private readonly RelojComedor _reloj;
    private readonly ILogger<BackupBackgroundService> _log;

    public BackupBackgroundService(
        IServiceScopeFactory scopeFactory,
        BackupsOptions opciones,
        RelojComedor reloj,
        ILogger<BackupBackgroundService> log)
    {
        _scopeFactory = scopeFactory;
        _opciones = opciones;
        _reloj = reloj;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opciones.Habilitado)
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var respaldo = scope.ServiceProvider.GetRequiredService<BackupService>();
                var ahora = _reloj.AhoraLocal;
                var hora = _opciones.ObtenerHora();

                var hayRespaldoHoy = respaldo.ObtenerUltimoRespaldo() is { } ultimo
                                     && File.GetLastWriteTime(ultimo).Date == ahora.Date;

                var debeRespaldar = !hayRespaldoHoy
                                    && (_opciones.EjecutarAlIniciar || TimeOnly.FromDateTime(ahora) >= hora);

                if (debeRespaldar)
                {
                    await respaldo.CrearRespaldoAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Falló el respaldo automático diario.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
