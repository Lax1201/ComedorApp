using Comedor.Printing;

namespace Comedor.Printing.Tests;

public sealed class TicketRendererTests
{
    private static TicketRenderer CrearRenderer(int columns = 48)
    {
        var opciones = TestOpciones.Crear(columns);
        opciones.StoreName = "Comedor Prueba";
        return new TicketRenderer(opciones);
    }

    [Fact]
    public void TicketCocina_ContieneLosDatosYNoPreciosPorLinea()
    {
        var renderer = CrearRenderer();

        var bytes = renderer.TicketCocinaEjemplo();
        var texto = EscPosPreview.Decodificar(bytes, "ibm858");

        Assert.Contains("COMANDA 012", texto);
        Assert.Contains("PARA AQUÍ", texto);
        Assert.Contains("Cliente: Peña", texto);
        Assert.Contains("1 x Porción de gallopinto", texto);
        Assert.Contains("1 x Salchicha parrillera", texto);
        Assert.Contains("2 x Pan", texto);
        Assert.Contains("- sin mantequilla", texto);
        Assert.Contains("1 x Café", texto);
        Assert.Contains("Obs: servir rápido", texto);
        Assert.Contains("TOTAL C$ 120.00", texto);
        Assert.Contains("COMANDA DE COCINA", texto);

        // Solo el total lleva moneda; no hay precios ni subtotales por línea.
        Assert.Equal(1, Contar(texto, "C$"));
        Assert.DoesNotContain("Precio", texto);
        Assert.DoesNotContain("Subtotal", texto);
        Assert.DoesNotContain("unitario", texto);
    }

    [Fact]
    public void Reimpresion_ContieneLaMarcaVisible()
    {
        var renderer = CrearRenderer();

        var texto = EscPosPreview.Decodificar(renderer.ReimpresionEjemplo(), "ibm858");

        Assert.Contains("REIMPRESIÓN", texto);
        Assert.Contains("COMANDA 012", texto);
    }

    [Fact]
    public void TicketCocina_UsaTipoParaLlevarCuandoSeIndica()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketCocinaModelo
        {
            Numero = 7,
            TipoPedido = TiposPedidoCocina.ParaLlevar,
            NombreCliente = "María",
            TotalCentavos = 5000,
            Lineas = [new LineaTicketCocina { Cantidad = 1, Producto = "Café" }],
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketCocina(modelo), "ibm858");

        Assert.Contains("COMANDA 007", texto);
        Assert.Contains("PARA LLEVAR", texto);
        Assert.Contains("Cliente: María", texto);
        Assert.Contains("TOTAL C$ 50.00", texto);
    }

    [Fact]
    public void TicketCocina_IncluyeCargoEmpaqueAntesDelTotal()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketCocinaModelo
        {
            Numero = 8,
            TipoPedido = TiposPedidoCocina.ParaLlevar,
            NombreCliente = "Pedro",
            TotalCentavos = 3000,
            CargoEmpaqueCentavos = 500,
            Lineas = [new LineaTicketCocina { Cantidad = 2, Producto = "Pan" }],
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketCocina(modelo), "ibm858");

        var indiceEmpaque = texto.IndexOf("Empaque para llevar: C$ 5.00", StringComparison.Ordinal);
        var indiceTotal = texto.IndexOf("TOTAL C$ 30.00", StringComparison.Ordinal);
        Assert.True(indiceEmpaque >= 0);
        Assert.True(indiceTotal > indiceEmpaque);
    }

    [Fact]
    public void TicketCocina_TresPlatosIguales_MuestraBannerCantidadPorPlatoYEmpaqueTotal()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketCocinaModelo
        {
            Numero = 9,
            TipoPedido = TiposPedidoCocina.ParaLlevar,
            NombreCliente = "Pedro",
            TotalCentavos = 9000,
            CantidadPlatos = 3,
            CargoEmpaqueCentavos = 1500,
            Lineas =
            [
                new LineaTicketCocina { Cantidad = 6, Producto = "Producto A", Observaciones = "Revuelto" },
                new LineaTicketCocina { Cantidad = 3, Producto = "Producto B" },
            ],
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketCocina(modelo), "ibm858");

        Assert.Contains("*** 3 PLATOS IGUALES ***", texto);
        Assert.Contains("Cada plato:", texto);
        Assert.Contains("2 x Producto A", texto);
        Assert.Contains("- Revuelto", texto);
        Assert.Contains("1 x Producto B", texto);
        Assert.DoesNotContain("6 x Producto A", texto);
        Assert.DoesNotContain("3 x Producto B", texto);
        Assert.Contains("Empaque (3 x C$ 5.00): C$ 15.00", texto);
        Assert.Contains("TOTAL C$ 90.00", texto);

        var indiceBanner = texto.IndexOf("*** 3 PLATOS IGUALES ***", StringComparison.Ordinal);
        var indiceCadaPlato = texto.IndexOf("Cada plato:", StringComparison.Ordinal);
        var indiceProducto = texto.IndexOf("2 x Producto A", StringComparison.Ordinal);
        var indiceEmpaque = texto.IndexOf("Empaque (3 x C$ 5.00): C$ 15.00", StringComparison.Ordinal);
        var indiceTotal = texto.IndexOf("TOTAL C$ 90.00", StringComparison.Ordinal);
        Assert.True(indiceBanner >= 0 && indiceCadaPlato > indiceBanner);
        Assert.True(indiceProducto > indiceCadaPlato);
        Assert.True(indiceEmpaque > indiceProducto);
        Assert.True(indiceTotal > indiceEmpaque);
    }

    [Fact]
    public void TicketCocina_Adicion_ImprimeSoloItemsDeLaRondaYResumen()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketCocinaModelo
        {
            Numero = 12,
            FechaHoraLocal = new DateTime(2026, 12, 8, 19, 30, 0),
            TipoPedido = TiposPedidoCocina.ParaLlevar,
            NombreCliente = "Peña",
            EsAdicion = true,
            NumeroRonda = 2,
            SubtotalAdicionCentavos = 2500,
            TotalCentavos = 6500,
            Lineas =
            [
                new LineaTicketCocina { Cantidad = 2, Producto = "Producto Nuevo", Observaciones = "sin sal" },
            ],
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketCocina(modelo), "ibm858");

        Assert.Contains("*** AGREGADO A COMANDA 012 ***", texto);
        Assert.Contains("ADICIÓN #2", texto);
        Assert.Contains("08/12/2026 19:30", texto);
        Assert.Contains("PARA LLEVAR", texto);
        Assert.Contains("Cliente: Peña", texto);
        Assert.Contains("2 x Producto Nuevo", texto);
        Assert.Contains("- sin sal", texto);
        Assert.DoesNotContain("Producto Original", texto);
        Assert.Contains("Subtotal adición", texto);
        Assert.Contains("C$ 25.00", texto);
        Assert.Contains("Nuevo total comanda", texto);
        Assert.Contains("C$ 65.00", texto);
        Assert.Contains("ADICIÓN A COCINA", texto);
        Assert.DoesNotContain("Empaque para llevar", texto);
    }

    [Fact]
    public void TicketCocina_UnPlatoMantieneElFormatoAnterior()
    {
        var renderer = CrearRenderer();

        var texto = EscPosPreview.Decodificar(renderer.TicketCocinaEjemplo(), "ibm858");

        Assert.DoesNotContain("PLATOS IGUALES", texto);
        Assert.DoesNotContain("Cada plato:", texto);
        Assert.Contains("TOTAL C$ 120.00", texto);
    }

    [Fact]
    public void TicketComprobanteCredito_ImprimeUltimoAbonoYSaldoPendiente()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketCreditoModelo
        {
            NombreCliente = "Cliente Prueba",
            Nota = "Cuenta familiar",
            FechaHoraLocal = new DateTime(2026, 12, 8, 18, 45, 0),
            SaldoPendienteCentavos = 600,
            UltimoAbonoCentavos = 400,
            UltimoAbonoFechaHoraLocal = new DateTime(2026, 12, 8, 18, 30, 0),
            UltimoAbonoNota = "Abono inicial",
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketComprobanteCredito(modelo), "ibm858");

        Assert.Contains("COMPROBANTE DE CRÉDITO", texto);
        Assert.Contains("08/12/2026 18:45", texto);
        Assert.Contains("Cliente: Cliente Prueba", texto);
        Assert.Contains("Nota: Cuenta familiar", texto);
        Assert.Contains("Último abono: C$ 4.00", texto);
        Assert.Contains("08/12/2026 18:30", texto);
        Assert.Contains("Abono inicial", texto);
        Assert.Contains("SALDO PENDIENTE", texto);
        Assert.Contains("C$ 6.00", texto);
        Assert.Contains("FIN DEL COMPROBANTE", texto);
    }

    [Fact]
    public void TicketComprobanteCredito_SinAbonos_IndicaSinAbonos()
    {
        var renderer = CrearRenderer();
        var texto = EscPosPreview.Decodificar(
            renderer.TicketComprobanteCredito(new TicketCreditoModelo
            {
                NombreCliente = "Cliente Nuevo",
                SaldoPendienteCentavos = 2500,
            }),
            "ibm858");

        Assert.Contains("Sin abonos registrados.", texto);
        Assert.Contains("C$ 25.00", texto);
    }

    [Fact]
    public void PruebaTexto_IncluyeAcentosYCodePageConfigurado()
    {
        var renderer = CrearRenderer();

        var texto = EscPosPreview.Decodificar(renderer.PruebaTexto(), "ibm858");

        Assert.Contains("PRUEBA DE TEXTO", texto);
        Assert.Contains("Acentos: áéíóúñÑ¿¡üÜ", texto);
        Assert.Contains("ESC t 19 / ibm858", texto);
    }

    [Fact]
    public void PruebaAcentos_IncluyeVariosEscTConEtiquetas()
    {
        var renderer = CrearRenderer();

        var texto = EscPosPreview.Decodificar(renderer.PruebaAcentos(), "ibm858");

        Assert.Contains("ESC t 0 / ibm437", texto);
        Assert.Contains("ESC t 2 / ibm850", texto);
        Assert.Contains("ESC t 3 / ibm860", texto);
        Assert.Contains("ESC t 16 / windows-1252", texto);
        Assert.Contains("ESC t 19 / ibm858", texto);
        Assert.Contains("ESC t 25 / windows-1257", texto);
        Assert.Contains("áéíóúñÑ¿¡üÜ", texto);
    }

    [Fact]
    public void PruebaAncho_ImprimeReglaDelAnchoConfigurado()
    {
        var renderer = CrearRenderer(columns: 42);

        var texto = EscPosPreview.Decodificar(renderer.PruebaAncho(), "ibm858");
        var lineas = texto.Split('\n');

        Assert.Contains($"Columnas configuradas: 42", texto);
        Assert.Contains(lineas, linea => linea.Length == 42 && linea.All(c => c == '='));
        Assert.Contains(lineas, linea => linea.Length == 42 && linea.StartsWith("1234567890", StringComparison.Ordinal));
    }

    [Fact]
    public void PruebaFormato_UsaNegritaTamanoYAlineaciones()
    {
        var renderer = CrearRenderer();

        var bytes = renderer.PruebaFormato();

        Assert.True(ContieneSubsecuencia(bytes, [0x1B, 0x45, 0x01])); // negrita
        Assert.True(ContieneSubsecuencia(bytes, [0x1D, 0x21, 0x01])); // alto x2
        Assert.True(ContieneSubsecuencia(bytes, [0x1D, 0x21, 0x10])); // ancho x2
        Assert.True(ContieneSubsecuencia(bytes, [0x1B, 0x61, 0x01])); // centrar
        Assert.True(ContieneSubsecuencia(bytes, [0x1B, 0x61, 0x02])); // derecha
    }

    [Fact]
    public void PruebaCorte_IncluyeComandosParcialTotalYConfigurado()
    {
        var renderer = CrearRenderer();

        var bytes = renderer.PruebaCorte();

        Assert.True(ContieneSubsecuencia(bytes, [0x1D, 0x56, 0x01]));
        Assert.True(ContieneSubsecuencia(bytes, [0x1D, 0x56, 0x00]));
        Assert.True(ContieneSubsecuencia(bytes, [0x1D, 0x56, 0x42, 0x03]));
    }

    [Fact]
    public void TicketReporteDiario_ContieneProductosPreciosYTotal()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketReporteDiarioModelo
        {
            FechaTexto = "07/12/2026",
            CantidadOrdenes = 2,
            TotalCentavos = 4500,
            Productos =
            [
                new LineaReporteDiario
                {
                    NombreProducto = "Pan",
                    Cantidad = 4,
                    PrecioUnitarioCentavos = 500,
                    SubtotalCentavos = 2000,
                },
                new LineaReporteDiario
                {
                    NombreProducto = "Café",
                    Cantidad = 1,
                    PrecioUnitarioCentavos = 2500,
                    SubtotalCentavos = 2500,
                },
            ],
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketReporteDiario(modelo), "ibm858");

        Assert.Contains("REPORTE DE VENTAS", texto);
        Assert.Contains("Fecha: 07/12/2026", texto);
        Assert.Contains("Órdenes: 2", texto);
        Assert.Contains("Pan", texto);
        Assert.Contains("4 x C$ 5.00 c/u", texto);
        Assert.Contains("C$ 20.00", texto);
        Assert.Contains("Café", texto);
        Assert.Contains("1 x C$ 25.00 c/u", texto);
        Assert.Contains("TOTAL GENERAL", texto);
        Assert.Contains("C$ 45.00", texto);
        Assert.DoesNotContain("GASTOS DEL DÍA", texto);
        Assert.DoesNotContain("NETO (VENTAS - GASTOS)", texto);
        Assert.DoesNotContain("COMANDA", texto);
    }

    [Fact]
    public void TicketReporteDiario_ConGastos_AgregaDesgloseYNeto()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketReporteDiarioModelo
        {
            FechaTexto = "07/12/2026",
            CantidadOrdenes = 2,
            TotalCentavos = 4500,
            TotalGastosCentavos = 1700,
            NetoCentavos = 2800,
            Productos =
            [
                new LineaReporteDiario
                {
                    NombreProducto = "Pan",
                    Cantidad = 4,
                    PrecioUnitarioCentavos = 500,
                    SubtotalCentavos = 2000,
                },
                new LineaReporteDiario
                {
                    NombreProducto = "Café",
                    Cantidad = 1,
                    PrecioUnitarioCentavos = 2500,
                    SubtotalCentavos = 2500,
                },
            ],
            Gastos =
            [
                new LineaGastoReporteDiario { Concepto = "Hielo", MontoCentavos = 500 },
                new LineaGastoReporteDiario { Concepto = "Gas", MontoCentavos = 1200 },
            ],
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketReporteDiario(modelo), "ibm858");

        Assert.Contains("TOTAL GENERAL", texto);
        Assert.Contains("C$ 45.00", texto);
        Assert.Contains("GASTOS DEL DÍA", texto);
        Assert.Contains("Hielo", texto);
        Assert.Contains("C$ 5.00", texto);
        Assert.Contains("Gas", texto);
        Assert.Contains("C$ 12.00", texto);
        Assert.Contains("TOTAL GASTOS", texto);
        Assert.Contains("C$ 17.00", texto);
        Assert.Contains("NETO (VENTAS - GASTOS)", texto);
        Assert.Contains("C$ 28.00", texto);
        Assert.Contains("FIN DEL REPORTE", texto);
        Assert.True(texto.IndexOf("TOTAL GENERAL", StringComparison.Ordinal)
            < texto.IndexOf("GASTOS DEL DÍA", StringComparison.Ordinal));
        Assert.True(texto.IndexOf("GASTOS DEL DÍA", StringComparison.Ordinal)
            < texto.IndexOf("TOTAL GASTOS", StringComparison.Ordinal));
        Assert.True(texto.IndexOf("TOTAL GASTOS", StringComparison.Ordinal)
            < texto.IndexOf("NETO (VENTAS - GASTOS)", StringComparison.Ordinal));
    }

    [Fact]
    public void TicketReporteDiario_Vacio_ImprimeMensaje()
    {
        var renderer = CrearRenderer();
        var modelo = new TicketReporteDiarioModelo
        {
            FechaTexto = "07/12/2026",
            CantidadOrdenes = 0,
            TotalCentavos = 0,
        };

        var texto = EscPosPreview.Decodificar(renderer.TicketReporteDiario(modelo), "ibm858");

        Assert.Contains("Sin ventas registradas.", texto);
        Assert.Contains("TOTAL GENERAL", texto);
    }

    [Fact]
    public void TicketCocina_ConCorteDeshabilitado_NoAgregaComandoConfigurado()
    {
        var opciones = TestOpciones.Crear();
        opciones.EnableCut = false;
        var renderer = new TicketRenderer(opciones);

        var bytes = renderer.TicketCocinaEjemplo();

        Assert.False(ContieneSubsecuencia(bytes, [0x1D, 0x56, 0x42, 0x03]));
    }

    private static int Contar(string texto, string buscado)
    {
        var contador = 0;
        var indice = 0;
        while ((indice = texto.IndexOf(buscado, indice, StringComparison.Ordinal)) >= 0)
        {
            contador++;
            indice += buscado.Length;
        }

        return contador;
    }

    private static bool ContieneSubsecuencia(byte[] datos, byte[] buscada)
    {
        if (buscada.Length == 0 || datos.Length < buscada.Length)
        {
            return false;
        }

        for (var i = 0; i <= datos.Length - buscada.Length; i++)
        {
            var coincide = true;
            for (var j = 0; j < buscada.Length; j++)
            {
                if (datos[i + j] != buscada[j])
                {
                    coincide = false;
                    break;
                }
            }

            if (coincide)
            {
                return true;
            }
        }

        return false;
    }
}

