using System.Text;
using Comedor.Printing;

namespace Comedor.Printing.Tests;

public sealed class EscPosBuilderTests
{
    [Fact]
    public void Inicializar_GeneraEscArroba()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Inicializar();

        Assert.Equal(new byte[] { 0x1B, 0x40 }, builder.Construir());
    }

    [Fact]
    public void CodePage_GeneraEscT()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.CodePage(19);

        Assert.Equal(new byte[] { 0x1B, 0x74, 19 }, builder.Construir());
    }

    [Fact]
    public void Negrita_GeneraEscE()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Negrita(true).Negrita(false);

        Assert.Equal(new byte[] { 0x1B, 0x45, 0x01, 0x1B, 0x45, 0x00 }, builder.Construir());
    }

    [Fact]
    public void Alinear_GeneraEscA()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Alinear(Alineacion.Derecha);

        Assert.Equal(new byte[] { 0x1B, 0x61, 0x02 }, builder.Construir());
    }

    [Fact]
    public void Tamano_GeneraGsBang()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Tamano(2, 2);

        Assert.Equal(new byte[] { 0x1D, 0x21, 0x11 }, builder.Construir());
    }

    [Fact]
    public void Avanzar_GeneraSaltosDeLinea()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Avanzar(3);

        Assert.Equal(new byte[] { 0x0A, 0x0A, 0x0A }, builder.Construir());
    }

    [Fact]
    public void Crudo_AgregaBytesSinTransformar()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Crudo(new byte[] { 0x0A, 0x1B, 0xFF });

        Assert.Equal(new byte[] { 0x0A, 0x1B, 0xFF }, builder.Construir());
    }

    [Fact]
    public void Corte_UsaElComandoConfigurado()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear());

        builder.Inicializar().Texto("Hola").Cortar();

        var esperado = new List<byte> { 0x1B, 0x40 };
        esperado.AddRange(Encoding.ASCII.GetBytes("Hola"));
        esperado.AddRange(new byte[] { 0x1D, 0x56, 0x42, 0x03 });

        Assert.Equal(esperado, builder.Construir());
    }

    [Fact]
    public void Corte_Deshabilitado_NoAgregaComando()
    {
        var opciones = TestOpciones.Crear();
        opciones.EnableCut = false;
        var builder = new EscPosBuilder(opciones);

        builder.Inicializar().Cortar();

        Assert.Equal(new byte[] { 0x1B, 0x40 }, builder.Construir());
    }

    [Fact]
    public void ParsearHex_AceptaEspaciosYPreijos0x()
    {
        var bytes = EscPosBuilder.ParsearHex("0x1D, 0x56  0x42-03");

        Assert.Equal(new byte[] { 0x1D, 0x56, 0x42, 0x03 }, bytes);
    }

    [Fact]
    public void ParsearHex_ConCantidadImpar_Lanza()
    {
        Assert.Throws<InvalidOperationException>(() => EscPosBuilder.ParsearHex("1D 5"));
    }

    [Fact]
    public void ParsearHex_ConCaracterInvalido_Lanza()
    {
        Assert.Throws<InvalidOperationException>(() => EscPosBuilder.ParsearHex("1D ZZ"));
    }

    [Fact]
    public void Linea_AjustaPorPalabrasAlAncho()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 10));

        builder.Linea("uno dos tres cuatro");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        Assert.Equal("uno dos\ntres\ncuatro\n", texto);
    }

    [Fact]
    public void Linea_PartePalabrasMasLargasQueElAncho()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 10));

        builder.Linea("abcdefghijkl");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        Assert.Equal("abcdefghij\nkl\n", texto);
    }

    [Fact]
    public void Linea_ConservaSangriaAlAjustar()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 12));

        builder.Linea("    - sin mantequilla");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        var lineas = texto.TrimEnd('\n').Split('\n');
        Assert.All(lineas, linea => Assert.StartsWith("    ", linea));
        Assert.All(lineas, linea => Assert.True(linea.Length <= 12));
    }

    [Fact]
    public void LineaDosColumnas_RellenaHastaElAncho()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 20));

        builder.LineaDosColumnas("Total", "C$ 120.00");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        var linea = texto.TrimEnd('\n');
        Assert.Equal(20, linea.Length);
        Assert.StartsWith("Total", linea);
        Assert.EndsWith("C$ 120.00", linea);
    }

    [Fact]
    public void LineaDosColumnas_AjustaIzquierdaLargaYColocaDerechaEnLaUltimaLinea()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 20));

        builder.LineaDosColumnas("Producto muy largo que no cabe", "C$ 100.00");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        var lineas = texto.TrimEnd('\n').Split('\n');
        Assert.All(lineas, linea => Assert.True(linea.Length <= 20));
        Assert.EndsWith("C$ 100.00", lineas[^1]);
    }

    [Fact]
    public void Separador_LlenaTodasLasColumnas()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 10));

        builder.Separador('=');

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        Assert.Equal("==========\n", texto);
    }

    [Fact]
    public void CaracterNoRepresentable_SeSustituyeYSeAdvierte()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(codificacion: "ibm437"));

        builder.Texto("€");

        Assert.Equal(new byte[] { (byte)'?' }, builder.Construir());
        Assert.Contains(builder.Advertencias, a => a.Contains('€') && a.Contains("sustituyó"));
    }

    [Fact]
    public void CaracterRepresentable_NoGeneraAdvertencia()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(codificacion: "ibm437"));

        builder.Texto("áéíóúñÑ¿¡üÜ");

        Assert.Empty(builder.Advertencias);
    }

    [Fact]
    public void TextoAcentos_EnIbm858_SeDecodificaCorrectamente()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(codificacion: "ibm858"));

        builder.Texto("áéíóúñÑ¿¡üÜ");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        Assert.Equal("áéíóúñÑ¿¡üÜ", texto);
        Assert.Empty(builder.Advertencias);
    }

    [Fact]
    public void Texto_RespetaSaltosDeLineaExplicitos()
    {
        var builder = new EscPosBuilder(TestOpciones.Crear(columns: 48));

        builder.Texto("uno\ndos");

        var texto = EscPosPreview.Decodificar(builder.Construir(), "ibm858");
        Assert.Equal("uno\ndos", texto);
    }
}
