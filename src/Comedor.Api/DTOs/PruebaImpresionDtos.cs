namespace Comedor.Api.DTOs;

public sealed record SaludGeneralRespuesta(
    bool Ok,
    string Version,
    DateTimeOffset Hora,
    string FechaOperativa,
    string Tienda);

public sealed record PruebaImpresionSolicitud(string? Tipo);

public sealed record PruebaEnviadaRespuesta(Guid IdPrueba, string? IdTransporte, string Estado);

public sealed record PruebaImpresionRespuesta(
    Guid IdPrueba,
    string Tipo,
    string Estado,
    string? IdTransporte,
    string? Mensaje,
    IReadOnlyList<string> Observaciones,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaActualizacion);

public sealed record CodePageRespuesta(int EscTId, string EncodingName);

public sealed record SaludRespuesta(string Estado, string Detalle, string FlagsCrudos);

public sealed record EstadoImpresionRespuesta(
    string Transporte,
    string Impresora,
    int Columnas,
    CodePageRespuesta CodePage,
    SaludRespuesta Salud,
    int ColaPendiente,
    int ColaEnProceso,
    int ColaEnviada,
    int PruebasEnCurso,
    bool PruebasHabilitadas,
    TrabajoImpresionDto? UltimoTrabajo);

public sealed record ImpresoraRespuesta(
    string Nombre,
    string Puerto,
    string Driver,
    string Estado,
    string FlagsCrudos);
