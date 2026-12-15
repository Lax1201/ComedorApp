namespace Comedor.Api.Entities;

public sealed class TrabajoImpresion
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? ComandaId { get; set; }

    public Comanda? Comanda { get; set; }

    public int? ClienteCreditoId { get; set; }

    public ClienteCredito? ClienteCredito { get; set; }

    public int NumeroIntento { get; set; } = 1;

    public int NumeroRonda { get; set; } = 1;

    public TipoImpresion TipoImpresion { get; set; }

    public EstadoImpresion Estado { get; set; } = EstadoImpresion.PENDIENTE;

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public DateTime? FechaEnvio { get; set; }

    public DateTime? FechaResultado { get; set; }

    public string? MensajeError { get; set; }

    public string? IdTransporte { get; set; }

    public string? FechaReporte { get; set; }
}
