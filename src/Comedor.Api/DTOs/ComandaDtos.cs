namespace Comedor.Api.DTOs;

public sealed record CrearComandaLineaDto(int ProductoId, int Cantidad, string? Observaciones);

public sealed record CrearComandaRequest(
    string? TipoPedido,
    string? NombreCliente,
    string? ObservacionesGenerales,
    string? ClaveIdempotencia,
    IReadOnlyList<CrearComandaLineaDto>? Lineas);

public sealed record ComandaResumenDto(
    Guid Id,
    string FechaOperativa,
    int NumeroDiario,
    string TipoPedido,
    string NombreCliente,
    long TotalCentavos,
    string EstadoPago,
    string EstadoImpresion,
    DateTime FechaCreacion,
    DateTime? FechaPago,
    bool Reutilizada = false);

public sealed record LineaComandaDto(
    long Id,
    int ProductoId,
    string NombreProducto,
    int Cantidad,
    long PrecioUnitarioCentavos,
    long SubtotalCentavos,
    string? Observaciones);

public sealed record TrabajoImpresionDto(
    Guid Id,
    int NumeroIntento,
    string TipoImpresion,
    string Estado,
    DateTime FechaCreacion,
    DateTime? FechaEnvio,
    DateTime? FechaResultado,
    string? IdTransporte,
    string? MensajeError,
    string? FechaReporte);

public sealed record ComandaDetalleDto(
    ComandaResumenDto Resumen,
    IReadOnlyList<LineaComandaDto> Lineas,
    IReadOnlyList<TrabajoImpresionDto> Trabajos);

public sealed record ListaComandasDto(
    int Pagina,
    int TamanoPagina,
    int Total,
    IReadOnlyList<ComandaResumenDto> Items);
