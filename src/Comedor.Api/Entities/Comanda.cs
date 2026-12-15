namespace Comedor.Api.Entities;

public sealed class Comanda
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string FechaOperativa { get; set; } = string.Empty;

    public int NumeroDiario { get; set; }

    public TipoPedido TipoPedido { get; set; }

    public string NombreCliente { get; set; } = string.Empty;

    public string? ObservacionesGenerales { get; set; }

    public int? ClienteCreditoId { get; set; }

    public ClienteCredito? ClienteCredito { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public long TotalCentavos { get; set; }

    public int CantidadPlatos { get; set; } = 1;

    public long CargoEmpaqueCentavos { get; set; }

    public EstadoPago EstadoPago { get; set; } = EstadoPago.SIN_PAGAR;

    public DateTime? FechaPago { get; set; }

    public string ClaveIdempotencia { get; set; } = string.Empty;

    public string HuellaSolicitud { get; set; } = string.Empty;

    public List<DetalleComanda> Detalles { get; set; } = [];

    public List<AdicionComanda> Adiciones { get; set; } = [];

    public List<TrabajoImpresion> TrabajosImpresion { get; set; } = [];
}
