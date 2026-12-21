namespace Comedor.Api.DTOs;

public sealed record CategoriaDto(int Id, string Nombre, int Orden, bool Activa);

public sealed record ProductoDto(
    int Id,
    int CategoriaId,
    string CategoriaNombre,
    string Nombre,
    string Unidad,
    long PrecioCentavos,
    bool Activo,
    int Orden,
    IReadOnlyList<string> OpcionesPreparacion,
    string? ImagenUrl = null);

public sealed record ComponentePlantillaDto(
    int ProductoId,
    string NombreProducto,
    long PrecioCentavos,
    int Cantidad);

public sealed record PlantillaDto(
    int Id,
    string Nombre,
    bool Activa,
    int Orden,
    long PrecioTotalCentavos,
    IReadOnlyList<ComponentePlantillaDto> Componentes);
