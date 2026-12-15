namespace Comedor.Api.DTOs;

public sealed record CrearGastoRequest(
    string? ClaveIdempotencia,
    string? Concepto,
    long MontoCentavos);

public sealed record GastoDto(
    Guid Id,
    string FechaOperativa,
    DateTime FechaCreacion,
    string Concepto,
    long MontoCentavos,
    bool Anulado,
    DateTime? FechaAnulacion,
    string? MotivoAnulacion);

public sealed record GastosDiaDto(
    string FechaOperativa,
    long TotalGastosCentavos,
    IReadOnlyList<GastoDto> Gastos,
    IReadOnlyList<string> ConceptosFrecuentes);

public sealed record AnularGastoRequest(string? Motivo);
