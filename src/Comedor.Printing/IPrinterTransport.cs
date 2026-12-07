namespace Comedor.Printing;

/// <summary>
/// Entrega bytes ya generados a una impresora y consulta el estado de los trabajos.
/// Ninguna implementación debe lanzar excepciones por impresora ausente: ese caso se
/// informa mediante <see cref="PrinterHealth.NoEncontrada"/>.
/// </summary>
public interface IPrinterTransport
{
    Task<TransportSubmitResult> SubmitAsync(byte[] data, string docName, CancellationToken ct);

    Task<TransportJobStatus> GetJobStatusAsync(string transportJobId, CancellationToken ct);

    Task<bool> TryCancelJobAsync(string transportJobId, CancellationToken ct);

    Task<PrinterHealth> GetHealthAsync(CancellationToken ct);
}
