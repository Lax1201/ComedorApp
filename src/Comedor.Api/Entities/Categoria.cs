namespace Comedor.Api.Entities;

public sealed class Categoria
{
    public int Id { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public int Orden { get; set; }

    public bool Activa { get; set; } = true;

    public List<Producto> Productos { get; set; } = [];
}
