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
        Assert.DoesNotContain("COMANDA", texto);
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

