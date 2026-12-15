namespace Comedor.Api.Entities;

public sealed class DetalleComanda
{
    public long Id { get; set; }

    public Guid ComandaId { get; set; }

    public Comanda? Comanda { get; set; }

    public int NumeroRonda { get; set; } = 1;

    public int ProductoId { get; set; }

    public Producto? Producto { get; set; }

    public string NombreProducto { get; set; } = string.Empty;

    public int Cantidad { get; set; }

    public long PrecioUnitarioCentavos { get; set; }

    public long SubtotalCentavos { get; set; }

    public string? Observaciones { get; set; }
}
