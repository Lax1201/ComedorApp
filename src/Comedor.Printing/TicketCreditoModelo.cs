namespace Comedor.Printing;

public sealed class TicketCreditoModelo
{
    public string NombreCliente { get; set; } = string.Empty;

    public string? Nota { get; set; }

    public DateTime FechaHoraLocal { get; set; } = DateTime.Now;

    public long SaldoPendienteCentavos { get; set; }

    public long? UltimoAbonoCentavos { get; set; }

    public DateTime? UltimoAbonoFechaHoraLocal { get; set; }

    public string? UltimoAbonoNota { get; set; }
}
