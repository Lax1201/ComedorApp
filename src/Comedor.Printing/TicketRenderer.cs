using System.Globalization;

namespace Comedor.Printing;

/// <summary>
/// Genera los tickets ESC/POS de prueba y el ticket de cocina de ejemplo.
/// Todos los anchos y code pages provienen de <see cref="PrintingOptions"/>.
/// </summary>
public sealed class TicketRenderer
{
    private static readonly (int Id, string Codificacion)[] CodePagesDePrueba =
    [
        (0, "ibm437"),
        (2, "ibm850"),
        (3, "ibm860"),
        (4, "ibm863"),
        (5, "ibm865"),
        (16, "windows-1252"),
        (17, "ibm866"),
        (18, "ibm852"),
        (19, "ibm858"),
        (25, "windows-1257"),
    ];

    private readonly PrintingOptions _opciones;

    public TicketRenderer(PrintingOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        _opciones = opciones;
    }

    public byte[] PruebaTexto()
    {
        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea(_opciones.StoreName)
            .Negrita(false)
            .Separador('-')
            .Linea("PRUEBA DE TEXTO")
            .Linea($"Fecha: {DateTime.Now:dd/MM/yyyy HH:mm:ss}")
            .Linea($"Code page: ESC t {_opciones.CodePage.EscTId} / {_opciones.CodePage.EncodingName}")
            .Linea("Si puede leer esta línea, la comunicación con la impresora funciona.")
            .Linea("ABC abc 0123456789")
            .Linea("Acentos: áéíóúñÑ¿¡üÜ")
            .Separador('-')
            .Alinear(Alineacion.Izquierda)
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    public byte[] PruebaAcentos()
    {
        var principal = CrearBuilder();
        principal.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea("PRUEBA DE ACENTOS")
            .Negrita(false)
            .Linea($"Actual: ESC t {_opciones.CodePage.EscTId} / {_opciones.CodePage.EncodingName}")
            .Separador('-')
            .Alinear(Alineacion.Izquierda);

        foreach (var (id, codificacion) in CodePagesDePrueba)
        {
            var opciones = _opciones.Clonar();
            opciones.CodePage.EncodingName = codificacion;

            var seccion = new EscPosBuilder(opciones);
            seccion.Inicializar()
                .CodePage(id)
                .Linea($"ESC t {id} / {codificacion}: áéíóúñÑ¿¡üÜ");

            principal.Crudo(seccion.Construir());
        }

        principal.CodePage(_opciones.CodePage.EscTId)
            .Separador('-')
            .Linea("Anote el número de la línea que se ve correcta.")
            .Alinear(Alineacion.Izquierda)
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return principal.Construir();
    }

    public byte[] PruebaAncho()
    {
        var regla = string.Concat(Enumerable.Repeat("1234567890", (_opciones.Columns / 10) + 1));
        regla = regla[.._opciones.Columns];

        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea("PRUEBA DE ANCHO")
            .Negrita(false)
            .Alinear(Alineacion.Izquierda)
            .Linea($"Columnas configuradas: {_opciones.Columns}")
            .Separador('=')
            .Linea(regla)
            .Linea(new string('=', _opciones.Columns))
            .Linea("123456789012345678901234567890123456789012345678901234567890")
            .Separador('=')
            .Linea("Observe hasta dónde llega la regla y dónde se parte la línea.")
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    public byte[] PruebaFormato()
    {
        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea("PRUEBA DE FORMATO")
            .Negrita(false)
            .Separador('-')
            .Alinear(Alineacion.Izquierda)
            .Linea("Normal: texto de referencia")
            .Negrita(true)
            .Linea("Negrita activada")
            .Negrita(false)
            .Alinear(Alineacion.Centro)
            .Linea("Alineación centro")
            .Alinear(Alineacion.Derecha)
            .Linea("Alineación derecha")
            .Alinear(Alineacion.Izquierda)
            .Tamano(1, 2)
            .Linea("DOBLE ALTO")
            .Tamano(1, 1)
            .Tamano(2, 1)
            .Linea("ANCHO x2")
            .Tamano(1, 1)
            .Tamano(2, 2)
            .Linea("2x2")
            .Tamano(1, 1)
            .Separador('-')
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    public byte[] PruebaCorte()
    {
        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea("PRUEBA DE CORTE")
            .Negrita(false)
            .Alinear(Alineacion.Izquierda)
            .Linea($"Avance previo configurado: {_opciones.FeedLinesBeforeCut} líneas")
            .Linea("Se probarán tres comandos en orden. Anote qué hace cada uno.")
            .Separador('-');

        AgregarCorte(b, "A) GS V 1 (corte parcial)", "1D 56 01");
        AgregarCorte(b, "B) GS V 0 (corte total)", "1D 56 00");
        AgregarCorte(
            b,
            string.IsNullOrWhiteSpace(_opciones.CutCommandHex)
                ? "C) comando configurado (vacío)"
                : $"C) comando configurado {_opciones.CutCommandHex}",
            _opciones.CutCommandHex);

        return b.Construir();
    }

    public byte[] TicketCocina(TicketCocinaModelo modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);

        if (modelo.EsAdicion)
        {
            return TicketCocinaAdicion(modelo);
        }

        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea(_opciones.StoreName)
            .Negrita(false)
            .Separador('-');

        if (modelo.Reimpresion)
        {
            b.Negrita(true)
                .Linea("*** REIMPRESIÓN ***")
                .Negrita(false)
                .Separador('-');
        }

        b.Tamano(2, 1)
            .Linea($"COMANDA {modelo.Numero.ToString("000", CultureInfo.InvariantCulture)}")
            .Tamano(1, 1)
            .Alinear(Alineacion.Izquierda)
            .LineaDosColumnas(
                string.Empty,
                modelo.FechaHoraLocal.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))
            .Negrita(true)
            .Linea(modelo.TipoPedido)
            .Negrita(false)
            .Linea($"Cliente: {modelo.NombreCliente}")
            .Separador('-');

        var cantidadPlatos = modelo.CantidadPlatos < 1 ? 1 : modelo.CantidadPlatos;

        if (cantidadPlatos > 1)
        {
            var avisoPlatos = $"*** {cantidadPlatos.ToString(CultureInfo.InvariantCulture)} PLATOS IGUALES ***";
            b.Alinear(Alineacion.Centro)
                .Negrita(true);

            if (avisoPlatos.Length * 2 <= _opciones.Columns)
            {
                b.Tamano(2, 1);
            }
            else
            {
                b.Tamano(1, 2);
            }

            b.Linea(avisoPlatos)
                .Tamano(1, 1)
                .Negrita(false)
                .Alinear(Alineacion.Izquierda)
                .Linea("Cada plato:")
                .Separador('-');
        }

        foreach (var linea in modelo.Lineas)
        {
            var cantidadPorPlato = cantidadPlatos > 1
                ? linea.Cantidad / cantidadPlatos
                : linea.Cantidad;

            b.Linea($"{cantidadPorPlato} x {linea.Producto}");
            if (!string.IsNullOrWhiteSpace(linea.Observaciones))
            {
                b.Linea($"    - {linea.Observaciones}");
            }
        }

        if (!string.IsNullOrWhiteSpace(modelo.ObservacionesGenerales))
        {
            b.Separador('-')
                .Linea($"Obs: {modelo.ObservacionesGenerales}");
        }

        b.Separador('-');

        if (modelo.CargoEmpaqueCentavos > 0)
        {
            if (cantidadPlatos > 1)
            {
                var empaquePorPlato = modelo.CargoEmpaqueCentavos / cantidadPlatos;
                b.Linea(
                    $"Empaque ({cantidadPlatos.ToString(CultureInfo.InvariantCulture)} x C$ {FormatearCordobas(empaquePorPlato)}): C$ {FormatearCordobas(modelo.CargoEmpaqueCentavos)}");
            }
            else
            {
                b.Linea($"Empaque para llevar: C$ {FormatearCordobas(modelo.CargoEmpaqueCentavos)}");
            }
        }

        b.LineaDosColumnas(string.Empty, $"TOTAL C$ {FormatearCordobas(modelo.TotalCentavos)}")
            .Separador('=')
            .Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea("COMANDA DE COCINA")
            .Negrita(false)
            .Alinear(Alineacion.Izquierda)
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    private byte[] TicketCocinaAdicion(TicketCocinaModelo modelo)
    {
        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea(_opciones.StoreName)
            .Negrita(false)
            .Separador('-');

        var ronda = modelo.NumeroRonda < 1 ? 1 : modelo.NumeroRonda;
        var numero = modelo.Numero.ToString("000", CultureInfo.InvariantCulture);
        var aviso = $"*** AGREGADO A COMANDA {numero} ***";
        b.Negrita(true);
        if (aviso.Length * 2 <= _opciones.Columns)
        {
            b.Tamano(2, 1);
        }
        else
        {
            b.Tamano(1, 2);
        }

        b.Linea(aviso)
            .Tamano(1, 1)
            .Linea($"ADICIÓN #{ronda.ToString(CultureInfo.InvariantCulture)}")
            .Negrita(false)
            .Alinear(Alineacion.Izquierda)
            .LineaDosColumnas(
                string.Empty,
                modelo.FechaHoraLocal.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))
            .Negrita(true)
            .Linea(modelo.TipoPedido)
            .Negrita(false)
            .Linea($"Cliente: {modelo.NombreCliente}")
            .Separador('-');

        foreach (var linea in modelo.Lineas)
        {
            b.Linea($"{linea.Cantidad} x {linea.Producto}");
            if (!string.IsNullOrWhiteSpace(linea.Observaciones))
            {
                b.Linea($"    - {linea.Observaciones}");
            }
        }

        b.Separador('-')
            .LineaDosColumnas("Subtotal adición", $"C$ {FormatearCordobas(modelo.SubtotalAdicionCentavos)}")
            .LineaDosColumnas("Nuevo total comanda", $"C$ {FormatearCordobas(modelo.TotalCentavos)}")
            .Separador('=')
            .Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea("ADICIÓN A COCINA")
            .Negrita(false)
            .Alinear(Alineacion.Izquierda)
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    public byte[] TicketComprobanteCredito(TicketCreditoModelo modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);

        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea(_opciones.StoreName)
            .Negrita(false)
            .Separador('-');

        var titulo = "COMPROBANTE DE CRÉDITO";
        b.Negrita(true);
        if (titulo.Length * 2 <= _opciones.Columns)
        {
            b.Tamano(2, 1);
        }
        else
        {
            b.Tamano(1, 2);
        }

        b.Linea(titulo)
            .Tamano(1, 1)
            .Negrita(false)
            .Linea(modelo.FechaHoraLocal.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))
            .Alinear(Alineacion.Izquierda)
            .Separador('-')
            .Linea($"Cliente: {modelo.NombreCliente}");

        if (!string.IsNullOrWhiteSpace(modelo.Nota))
        {
            b.Linea($"Nota: {modelo.Nota}");
        }

        b.Separador('-');

        if (modelo.UltimoAbonoCentavos is > 0)
        {
            b.Linea($"Último abono: C$ {FormatearCordobas(modelo.UltimoAbonoCentavos.Value)}");
            if (modelo.UltimoAbonoFechaHoraLocal is not null)
            {
                b.Linea($"    {modelo.UltimoAbonoFechaHoraLocal.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}");
            }

            if (!string.IsNullOrWhiteSpace(modelo.UltimoAbonoNota))
            {
                b.Linea($"    {modelo.UltimoAbonoNota}");
            }
        }
        else
        {
            b.Linea("Sin abonos registrados.");
        }

        b.Separador('-')
            .Negrita(true)
            .LineaDosColumnas(
                "SALDO PENDIENTE",
                $"C$ {FormatearCordobas(modelo.SaldoPendienteCentavos)}")
            .Negrita(false)
            .Separador('=')
            .Alinear(Alineacion.Centro)
            .Linea("FIN DEL COMPROBANTE")
            .Alinear(Alineacion.Izquierda)
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    public byte[] TicketReporteDiario(TicketReporteDiarioModelo modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);

        var b = CrearBuilder();
        b.Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea(_opciones.StoreName)
            .Negrita(false)
            .Linea("REPORTE DE VENTAS")
            .Linea($"Fecha: {modelo.FechaTexto}")
            .Linea($"Órdenes: {modelo.CantidadOrdenes}")
            .Separador('-')
            .Alinear(Alineacion.Izquierda);

        if (modelo.Productos.Count == 0)
        {
            b.Linea("Sin ventas registradas.");
        }
        else
        {
            foreach (var producto in modelo.Productos)
            {
                b.Linea(producto.NombreProducto)
                    .Linea($"  {producto.Cantidad} x C$ {FormatearCordobas(producto.PrecioUnitarioCentavos)} c/u")
                    .LineaDosColumnas(
                        "  Subtotal",
                        $"C$ {FormatearCordobas(producto.SubtotalCentavos)}");
            }
        }

        b.Separador('=')
            .Negrita(true)
            .LineaDosColumnas(
                "TOTAL GENERAL",
                $"C$ {FormatearCordobas(modelo.TotalCentavos)}")
            .Negrita(false);

        if (modelo.Gastos.Count > 0)
        {
            b.Separador('-')
                .Alinear(Alineacion.Centro)
                .Negrita(true)
                .Linea("GASTOS DEL DÍA")
                .Negrita(false)
                .Alinear(Alineacion.Izquierda);

            foreach (var gasto in modelo.Gastos)
            {
                b.LineaDosColumnas(
                    gasto.Concepto,
                    $"C$ {FormatearCordobas(gasto.MontoCentavos)}");
            }

            b.Separador('-')
                .LineaDosColumnas(
                    "TOTAL GASTOS",
                    $"C$ {FormatearCordobas(modelo.TotalGastosCentavos)}")
                .Negrita(true)
                .LineaDosColumnas(
                    "NETO (VENTAS - GASTOS)",
                    $"C$ {FormatearCordobas(modelo.NetoCentavos)}")
                .Negrita(false);
        }

        b.Separador('=')
            .Alinear(Alineacion.Centro)
            .Linea("FIN DEL REPORTE")
            .Alinear(Alineacion.Izquierda)
            .Avanzar(_opciones.FeedLinesBeforeCut)
            .Cortar();

        return b.Construir();
    }

    public byte[] TicketCocinaEjemplo(bool reimpresion = false)
    {
        var modelo = new TicketCocinaModelo
        {
            Numero = 12,
            FechaHoraLocal = DateTime.Now,
            TipoPedido = TiposPedidoCocina.ParaAqui,
            NombreCliente = "Peña",
            ObservacionesGenerales = "servir rápido",
            TotalCentavos = 12000,
            Reimpresion = reimpresion,
            Lineas =
            [
                new LineaTicketCocina { Cantidad = 1, Producto = "Porción de gallopinto" },
                new LineaTicketCocina { Cantidad = 1, Producto = "Salchicha parrillera" },
                new LineaTicketCocina { Cantidad = 2, Producto = "Pan", Observaciones = "sin mantequilla" },
                new LineaTicketCocina { Cantidad = 1, Producto = "Café" },
            ],
        };

        return TicketCocina(modelo);
    }

    public byte[] ReimpresionEjemplo() => TicketCocinaEjemplo(reimpresion: true);

    private EscPosBuilder CrearBuilder()
    {
        return new EscPosBuilder(_opciones)
            .Inicializar()
            .CodePage(_opciones.CodePage.EscTId);
    }

    private void AgregarCorte(EscPosBuilder builder, string etiqueta, string comandoHex)
    {
        builder.Linea(etiqueta)
            .Avanzar(_opciones.FeedLinesBeforeCut);

        var comando = EscPosBuilder.ParsearHex(comandoHex, "comando de corte");
        if (comando.Length > 0)
        {
            builder.Crudo(comando);
        }
    }

    private static string FormatearCordobas(long centavos)
    {
        return (centavos / 100m).ToString("0.00", CultureInfo.InvariantCulture);
    }
}

