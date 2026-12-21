namespace Comedor.Api.Entities;

public sealed class Producto
{
    public int Id { get; set; }

    public int CategoriaId { get; set; }

    public Categoria? Categoria { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public string Unidad { get; set; } = "unidad";

    public long PrecioCentavos { get; set; }

    public bool Activo { get; set; } = true;

    public int Orden { get; set; }

    public string? ImagenArchivo { get; set; }

    /// <summary>
    /// Preparaciones obligatorias que debe elegir el cliente (por ejemplo "Revuelto").
    /// Vacío cuando el producto no requiere selección.
    /// </summary>
    public List<string> OpcionesPreparacion { get; set; } = [];

    public List<PlantillaPedidoDetalle> PlantillaDetalles { get; set; } = [];
}
