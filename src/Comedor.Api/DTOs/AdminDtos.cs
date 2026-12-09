namespace Comedor.Api.DTOs;

public sealed record LoginAdminSolicitud(string? Pin);

public sealed record LoginAdminRespuesta(string Token, DateTimeOffset ExpiraEn);

public sealed record GuardarCategoriaSolicitud(string? Nombre, int Orden, bool Activa);

public sealed record GuardarProductoSolicitud(
    int CategoriaId,
    string? Nombre,
    string? Unidad,
    long PrecioCentavos,
    bool Activo,
    int Orden,
    IReadOnlyList<string>? OpcionesPreparacion = null);

public sealed record ComponentePlantillaSolicitud(int ProductoId, int Cantidad);

public sealed record GuardarPlantillaSolicitud(
    string? Nombre,
    bool Activa,
    int Orden,
    IReadOnlyList<ComponentePlantillaSolicitud>? Componentes);

public sealed record EstadoAdminRespuesta(
    string Version,
    long UptimeSegundos,
    long TamanoBaseDatosBytes,
    string? UltimoRespaldo,
    DateTimeOffset? FechaUltimoRespaldo,
    SaludRespuesta SaludImpresora,
    int ColaPendiente,
    int ColaEnProceso,
    int ColaEnviada,
    int OrdenesHoy,
    long TotalHoyCentavos,
    int TotalCategorias,
    int TotalProductos,
    int TotalPlantillas);

public sealed record RespaldoRespuesta(string Ruta, long TamanoBytes, DateTimeOffset Fecha);
