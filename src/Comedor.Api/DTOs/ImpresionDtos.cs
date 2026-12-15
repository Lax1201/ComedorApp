namespace Comedor.Api.DTOs;

public sealed record ReimpresionRespuesta(Guid IdTrabajo, int NumeroIntento, string Estado);

public sealed record ImpresionComandaRespuesta(Guid ComandaId, IReadOnlyList<TrabajoImpresionDto> Trabajos);

public sealed record TicketPreviewDto(Guid? ComandaId, string Titulo, string Texto);
