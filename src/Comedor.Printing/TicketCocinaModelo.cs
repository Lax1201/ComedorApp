namespace Comedor.Printing;

/// <summary>
/// Modelo simple del ticket de cocina. En la Fase 2 se alimentará desde la base de datos.
/// Por diseño no incluye precios por línea: solo el total discreto al final.
/// </summary>
public sealed class TicketCocinaModelo
{
    public int Numero { get; set; }

    public DateTime FechaHoraLocal { get; set; } = DateTime.Now;

    public string TipoPedido { get; set; } = TiposPedidoCocina.ParaAqui;

    public string NombreCliente { get; set; } = string.Empty;

    public string? ObservacionesGenerales { get; set; }

    public long TotalCentavos { get; set; }

    public int CantidadPlatos { get; set; } = 1;

    public long CargoEmpaqueCentavos { get; set; }

    public bool Reimpresion { get; set; }

    public bool EsAdicion { get; set; }

    public int NumeroRonda { get; set; } = 1;

    public long SubtotalAdicionCentavos { get; set; }

    public IReadOnlyList<LineaTicketCocina> Lineas { get; set; } = [];
}

public sealed class LineaTicketCocina
{
    public int Cantidad { get; set; } = 1;

    public string Producto { get; set; } = string.Empty;

    public string? Observaciones { get; set; }
}

public static class TiposPedidoCocina
{
    public const string ParaAqui = "PARA AQUÍ";
    public const string ParaLlevar = "PARA LLEVAR";
}
