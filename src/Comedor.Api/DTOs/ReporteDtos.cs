namespace Comedor.Api.DTOs;

public sealed record LineaReporteDto(
    int ProductoId,
    string NombreProducto,
    long PrecioUnitarioCentavos,
    int Cantidad,
    long SubtotalCentavos);

public sealed record LineaGastoReporteDto(
    string Concepto,
    long MontoCentavos,
    DateTime FechaCreacion);

public sealed record ReporteDiarioDto(
    string FechaOperativa,
    int CantidadOrdenes,
    long TotalCentavos,
    IReadOnlyList<LineaReporteDto> Productos,
    long TotalCreditoGeneradoCentavos = 0,
    long TotalAbonosCreditoCentavos = 0,
    IReadOnlyList<LineaGastoReporteDto>? Gastos = null,
    long TotalGastosCentavos = 0,
    long NetoCentavos = 0);

public sealed record ReporteImpresionRespuesta(
    Guid IdTrabajo,
    string Estado,
    string FechaOperativa);
