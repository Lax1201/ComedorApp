namespace Comedor.Api.DTOs;

public sealed record LineaReporteDto(
    int ProductoId,
    string NombreProducto,
    long PrecioUnitarioCentavos,
    int Cantidad,
    long SubtotalCentavos);

public sealed record ReporteDiarioDto(
    string FechaOperativa,
    int CantidadOrdenes,
    long TotalCentavos,
    IReadOnlyList<LineaReporteDto> Productos);

public sealed record ReporteImpresionRespuesta(
    Guid IdTrabajo,
    string Estado,
    string FechaOperativa);
