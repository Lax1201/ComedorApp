namespace Comedor.Api.Entities;

public sealed class PlantillaPedidoDetalle
{
    public int Id { get; set; }

    public int PlantillaId { get; set; }

    public PlantillaPedido? Plantilla { get; set; }

    public int ProductoId { get; set; }

    public Producto? Producto { get; set; }

    public int Cantidad { get; set; } = 1;
}
