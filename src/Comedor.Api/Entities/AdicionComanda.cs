namespace Comedor.Api.Entities;

public sealed class AdicionComanda
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ComandaId { get; set; }

    public Comanda? Comanda { get; set; }

    public int NumeroRonda { get; set; }

    public string ClaveIdempotencia { get; set; } = string.Empty;

    public string HuellaSolicitud { get; set; } = string.Empty;

    public long SubtotalCentavos { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public Guid TrabajoImpresionId { get; set; }

    public TrabajoImpresion? TrabajoImpresion { get; set; }
}
