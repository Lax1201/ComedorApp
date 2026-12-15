namespace Comedor.Api.Entities;

public sealed class ClienteCredito
{
    public int Id { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public string? Nota { get; set; }

    public bool Activo { get; set; } = true;

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public List<Comanda> Comandas { get; set; } = [];

    public List<AbonoCredito> Abonos { get; set; } = [];
}
