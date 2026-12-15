namespace Comedor.Api.DTOs;

public sealed record CrearComandaLineaDto(int ProductoId, int Cantidad, string? Observaciones);

public sealed record CrearComandaRequest(
    string? TipoPedido,
    string? NombreCliente,
    string? ObservacionesGenerales,
    string? ClaveIdempotencia,
    IReadOnlyList<CrearComandaLineaDto>? Lineas,
    int CantidadPlatos = 1,
    int? ClienteCreditoId = null);

public sealed record PasarCreditoRequest(int? ClienteCreditoId);

public sealed record CrearAdicionRequest(
    string? ClaveIdempotencia,
    IReadOnlyList<CrearComandaLineaDto>? Lineas);

public sealed record AdicionComandaDto(
    Guid Id,
    Guid ComandaId,
    int NumeroRonda,
    long SubtotalCentavos,
    Guid TrabajoImpresionId,
    ComandaResumenDto Comanda,
    bool Reutilizada = false);

public sealed record ComandaResumenDto(
    Guid Id,
    string FechaOperativa,
    int NumeroDiario,
    string TipoPedido,
    string NombreCliente,
    long TotalCentavos,
    long CargoEmpaqueCentavos,
    int CantidadPlatos,
    string EstadoPago,
    string EstadoImpresion,
    DateTime FechaCreacion,
    DateTime? FechaPago,
    bool Reutilizada = false,
    int? ClienteCreditoId = null);

public sealed record LineaComandaDto(
    long Id,
    int ProductoId,
    string NombreProducto,
    int Cantidad,
    long PrecioUnitarioCentavos,
    long SubtotalCentavos,
    string? Observaciones,
    int NumeroRonda);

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
    string? FechaReporte,
    int NumeroRonda);

public sealed record ComandaDetalleDto(
    ComandaResumenDto Resumen,
    IReadOnlyList<LineaComandaDto> Lineas,
    IReadOnlyList<TrabajoImpresionDto> Trabajos,
    int CantidadPlatos);

public sealed record ListaComandasDto(
    int Pagina,
    int TamanoPagina,
    int Total,
    IReadOnlyList<ComandaResumenDto> Items);
