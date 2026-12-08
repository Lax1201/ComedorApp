namespace Comedor.Api.Services;

/// <summary>
/// Serializa los envíos al transporte (cola de comandas y pruebas administrativas)
/// para no intercalar trabajos en la impresora.
/// </summary>
public sealed class PrintSubmissionGate
{
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    public Task EsperarAsync(CancellationToken ct) => _semaforo.WaitAsync(ct);

    public void Liberar() => _semaforo.Release();
}
