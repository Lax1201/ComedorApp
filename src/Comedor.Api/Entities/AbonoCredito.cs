namespace Comedor.Api.Entities;

public sealed class AbonoCredito
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public int ClienteCreditoId { get; set; }

    public ClienteCredito? ClienteCredito { get; set; }

    public long MontoCentavos { get; set; }

    public string? Nota { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public string FechaOperativa { get; set; } = string.Empty;

    public string ClaveIdempotencia { get; set; } = string.Empty;

    public string HuellaSolicitud { get; set; } = string.Empty;

    public bool Anulado { get; set; }

    public DateTime? FechaAnulacion { get; set; }

    public string? MotivoAnulacion { get; set; }
}
