namespace Comedor.Api.Entities;

public sealed class GastoMiscelaneo
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string FechaOperativa { get; set; } = string.Empty;

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public string Concepto { get; set; } = string.Empty;

    public long MontoCentavos { get; set; }

    public string ClaveIdempotencia { get; set; } = string.Empty;

    public string HuellaSolicitud { get; set; } = string.Empty;

    public bool Anulado { get; set; }

    public DateTime? FechaAnulacion { get; set; }

    public string? MotivoAnulacion { get; set; }
}
