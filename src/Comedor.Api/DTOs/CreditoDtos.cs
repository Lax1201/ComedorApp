namespace Comedor.Api.DTOs;

public sealed record GuardarClienteCreditoSolicitud(
    string? Nombre,
    string? Nota,
    bool Activo = true);

public sealed record ClienteCreditoDto(
    int Id,
    string Nombre,
    string? Nota,
    bool Activo,
    DateTime FechaCreacion,
    long SaldoPendienteCentavos,
    int OrdenesPendientes,
    DateTime? UltimaActividad);

public sealed record ComandaCreditoDto(
    Guid Id,
    string FechaOperativa,
    int NumeroDiario,
    string TipoPedido,
    string EstadoPago,
    long TotalCentavos,
    DateTime FechaCreacion,
    DateTime? FechaPago,
    int CantidadPlatos);

public sealed record AbonoCreditoDto(
    Guid Id,
    int ClienteCreditoId,
    long MontoCentavos,
    string? Nota,
    DateTime FechaCreacion,
    string FechaOperativa,
    bool Anulado,
    DateTime? FechaAnulacion,
    string? MotivoAnulacion);

public sealed record ClienteCreditoDetalleDto(
    ClienteCreditoDto Cliente,
    long TotalCargosCentavos,
    long TotalAbonosVigentesCentavos,
    IReadOnlyList<ComandaCreditoDto> Comandas,
    IReadOnlyList<AbonoCreditoDto> Abonos);

public sealed record CrearAbonoRequest(
    string? ClaveIdempotencia,
    long MontoCentavos,
    string? Nota);

public sealed record AbonoCreditoRespuesta(
    AbonoCreditoDto Abono,
    ClienteCreditoDetalleDto Cliente,
    bool Reutilizada = false);

public sealed record AnularAbonoRequest(string? Motivo);

public sealed record ComprobanteCreditoRespuesta(
    Guid IdTrabajo,
    string Estado,
    int ClienteCreditoId);
