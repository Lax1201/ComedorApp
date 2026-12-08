namespace Comedor.Printing;

/// <summary>Modelo del reporte diario de ventas para la impresión térmica.</summary>
public sealed class TicketReporteDiarioModelo
{
    public string FechaTexto { get; set; } = string.Empty;

    public int CantidadOrdenes { get; set; }

    public long TotalCentavos { get; set; }

    public IReadOnlyList<LineaReporteDiario> Productos { get; set; } = [];
}

public sealed class LineaReporteDiario
{
    public string NombreProducto { get; set; } = string.Empty;

    public int Cantidad { get; set; }

    public long PrecioUnitarioCentavos { get; set; }

    public long SubtotalCentavos { get; set; }
}
