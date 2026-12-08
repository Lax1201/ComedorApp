namespace Comedor.Api.Services;

/// <summary>Despierta a la cola de impresión cuando se encola un trabajo nuevo.</summary>
public sealed class PrintQueueSignal
{
    private readonly SemaphoreSlim _semaforo = new(0, 1);

    public void Notificar()
    {
        try
        {
            _semaforo.Release();
        }
        catch (SemaphoreFullException)
        {
            // Ya había una notificación pendiente; el consumidor revisará la cola completa.
        }
    }

    public Task EsperarAsync(TimeSpan tiempoMaximo, CancellationToken ct) =>
        _semaforo.WaitAsync(tiempoMaximo, ct);
}
