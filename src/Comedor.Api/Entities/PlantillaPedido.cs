namespace Comedor.Api.Entities;

public sealed class PlantillaPedido
{
    public int Id { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public bool Activa { get; set; } = true;

    public int Orden { get; set; }

    public List<PlantillaPedidoDetalle> Detalles { get; set; } = [];
}
