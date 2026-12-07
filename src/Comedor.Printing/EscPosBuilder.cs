using System.Text;

namespace Comedor.Printing;

public enum Alineacion
{
    Izquierda = 0,
    Centro = 1,
    Derecha = 2,
}

/// <summary>
/// Constructor de comandos ESC/POS. No depende de Windows ni de ASP.NET.
/// Ajusta el texto a <see cref="Columnas"/> y sustituye por '?' los caracteres
/// que no se pueden representar en el code page configurado.
/// </summary>
public sealed class EscPosBuilder
{
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;
    private const byte Lf = 0x0A;

    private readonly List<byte> _datos = new();
    private readonly List<string> _advertencias = new();
    private readonly HashSet<string> _caracteresAdvertidos = new(StringComparer.Ordinal);
    private readonly Encoding _codificacion;
    private readonly bool _corteHabilitado;
    private readonly byte[] _comandoCorte;

    public EscPosBuilder(PrintingOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);

        if (opciones.Columns < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(opciones), "Printing:Columns debe ser mayor que cero.");
        }

        Columnas = opciones.Columns;
        _corteHabilitado = opciones.EnableCut;
        _comandoCorte = ParsearHex(opciones.CutCommandHex, "Printing:CutCommandHex");

        try
        {
            _codificacion = CodificacionEscPos.Obtener(
                opciones.CodePage.EncodingName,
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ReplacementFallback);
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException(
                $"El code page '{opciones.CodePage.EncodingName}' no está disponible en este equipo. " +
                "Revise Printing:CodePage:EncodingName en appsettings.json.",
                nameof(opciones),
                ex);
        }
    }

    public int Columnas { get; }

    public string NombreCodificacion => _codificacion.WebName;

    public IReadOnlyList<string> Advertencias => _advertencias;

    public EscPosBuilder Inicializar()
    {
        _datos.Add(Esc);
        _datos.Add((byte)'@');
        return this;
    }

    public EscPosBuilder CodePage(int escTId)
    {
        if (escTId is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(escTId), "El identificador ESC t debe estar entre 0 y 255.");
        }

        _datos.Add(Esc);
        _datos.Add((byte)'t');
        _datos.Add((byte)escTId);
        return this;
    }

    public EscPosBuilder Alinear(Alineacion alineacion)
    {
        if (!Enum.IsDefined(alineacion))
        {
            throw new ArgumentOutOfRangeException(nameof(alineacion));
        }

        _datos.Add(Esc);
        _datos.Add((byte)'a');
        _datos.Add((byte)alineacion);
        return this;
    }

    public EscPosBuilder Negrita(bool activa)
    {
        _datos.Add(Esc);
        _datos.Add((byte)'E');
        _datos.Add(activa ? (byte)1 : (byte)0);
        return this;
    }

    public EscPosBuilder Tamano(int ancho, int alto)
    {
        if (ancho is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(ancho), "El ancho debe estar entre 1 y 8.");
        }

        if (alto is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(alto), "El alto debe estar entre 1 y 8.");
        }

        _datos.Add(Gs);
        _datos.Add((byte)'!');
        _datos.Add((byte)(((ancho - 1) << 4) | (alto - 1)));
        return this;
    }

    public EscPosBuilder Texto(string texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return this;
        }

        var normalizado = texto.Replace("\r\n", "\n").Replace('\r', '\n');
        var parrafos = normalizado.Split('\n');
        for (var i = 0; i < parrafos.Length; i++)
        {
            if (i > 0)
            {
                _datos.Add(Lf);
            }

            EscribirParrafo(parrafos[i]);
        }

        return this;
    }

    public EscPosBuilder Linea(string texto = "")
    {
        EscribirParrafo(texto ?? string.Empty);
        _datos.Add(Lf);
        return this;
    }

    public EscPosBuilder Separador(char caracter = '-')
    {
        EscribirSinAjuste(new string(caracter, Columnas));
        _datos.Add(Lf);
        return this;
    }

    public EscPosBuilder LineaDosColumnas(string izquierda, string derecha)
    {
        izquierda = (izquierda ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
        derecha = (derecha ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');

        var longitudIzquierda = izquierda.Length;
        var longitudDerecha = derecha.Length;

        if (longitudDerecha < Columnas && longitudIzquierda + longitudDerecha < Columnas)
        {
            EscribirSinAjuste(izquierda + new string(' ', Columnas - longitudIzquierda - longitudDerecha) + derecha);
            _datos.Add(Lf);
            return this;
        }

        if (longitudDerecha < Columnas && longitudIzquierda + longitudDerecha == Columnas)
        {
            EscribirSinAjuste(izquierda + derecha);
            _datos.Add(Lf);
            return this;
        }

        if (longitudDerecha < Columnas)
        {
            var anchoIzquierda = Math.Max(1, Columnas - longitudDerecha - 1);
            var lineasIzquierda = EnvolverPalabras(izquierda, anchoIzquierda);
            for (var i = 0; i < lineasIzquierda.Count; i++)
            {
                var linea = lineasIzquierda[i];
                if (i == lineasIzquierda.Count - 1)
                {
                    var relleno = Math.Max(1, Columnas - linea.Length - longitudDerecha);
                    EscribirSinAjuste(linea + new string(' ', relleno) + derecha);
                }
                else
                {
                    EscribirSinAjuste(linea);
                }

                _datos.Add(Lf);
            }

            return this;
        }

        if (longitudIzquierda == 0)
        {
            EscribirSinAjuste(new string(' ', Math.Max(0, Columnas - longitudDerecha)) + derecha);
            _datos.Add(Lf);
            return this;
        }

        foreach (var linea in EnvolverPalabras(izquierda, Columnas))
        {
            EscribirSinAjuste(linea);
            _datos.Add(Lf);
        }

        foreach (var linea in EnvolverPalabras(derecha, Columnas))
        {
            EscribirSinAjuste(new string(' ', Math.Max(0, Columnas - linea.Length)) + linea);
            _datos.Add(Lf);
        }

        return this;
    }

    public EscPosBuilder Avanzar(int lineas)
    {
        if (lineas < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lineas), "La cantidad de líneas no puede ser negativa.");
        }

        for (var i = 0; i < lineas; i++)
        {
            _datos.Add(Lf);
        }

        return this;
    }

    public EscPosBuilder Cortar()
    {
        if (!_corteHabilitado || _comandoCorte.Length == 0)
        {
            return this;
        }

        Crudo(_comandoCorte);
        return this;
    }

    public EscPosBuilder Crudo(ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            _datos.Add(b);
        }

        return this;
    }

    public byte[] Construir() => _datos.ToArray();

    /// <summary>
    /// Convierte una cadena hexadecimal ("1D 56 42 03" o "0x1D,0x56") en bytes.
    /// </summary>
    public static byte[] ParsearHex(string? hex, string nombreConfiguracion = "comando")
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return [];
        }

        var limpio = new StringBuilder(hex.Length);
        for (var i = 0; i < hex.Length;)
        {
            var c = hex[i];
            if (char.IsWhiteSpace(c) || c is ',' or ';' or ':' or '-')
            {
                i++;
                continue;
            }

            if (c == '0' && i + 1 < hex.Length && (hex[i + 1] == 'x' || hex[i + 1] == 'X'))
            {
                i += 2;
                continue;
            }

            limpio.Append(c);
            i++;
        }

        if (limpio.Length % 2 != 0)
        {
            throw new InvalidOperationException(
                $"{nombreConfiguracion} debe contener una cantidad par de dígitos hexadecimales. Valor recibido: '{hex}'.");
        }

        try
        {
            return Convert.FromHexString(limpio.ToString());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException(
                $"{nombreConfiguracion} contiene caracteres que no son hexadecimales. Valor recibido: '{hex}'.",
                ex);
        }
    }

    private void EscribirParrafo(string texto)
    {
        var lineas = EnvolverPalabras(texto, Columnas);
        for (var i = 0; i < lineas.Count; i++)
        {
            if (i > 0)
            {
                _datos.Add(Lf);
            }

            EscribirSinAjuste(lineas[i]);
        }
    }

    private void EscribirSinAjuste(string texto)
    {
        foreach (var rune in texto.EnumerateRunes())
        {
            var representacion = rune.ToString();
            try
            {
                _datos.AddRange(_codificacion.GetBytes(representacion));
            }
            catch (EncoderFallbackException)
            {
                _datos.Add((byte)'?');
                if (_caracteresAdvertidos.Add(representacion))
                {
                    _advertencias.Add(
                        $"El carácter '{representacion}' no es representable en el code page '{NombreCodificacion}'; se sustituyó por '?'.");
                }
            }
        }
    }

    private static List<string> EnvolverPalabras(string texto, int ancho)
    {
        ancho = Math.Max(1, ancho);
        var lineas = new List<string>();

        if (string.IsNullOrEmpty(texto))
        {
            lineas.Add(string.Empty);
            return lineas;
        }

        var sangria = 0;
        while (sangria < texto.Length && texto[sangria] == ' ')
        {
            sangria++;
        }

        if (sangria >= ancho)
        {
            sangria = Math.Max(0, ancho - 1);
        }

        var prefijo = new string(' ', sangria);
        var contenido = texto[sangria..].Replace('\t', ' ');
        var palabras = contenido.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palabras.Length == 0)
        {
            lineas.Add(prefijo);
            return lineas;
        }

        var anchoUtil = Math.Max(1, ancho - sangria);
        var actual = new StringBuilder();
        foreach (var palabra in palabras)
        {
            foreach (var trozo in PartirPalabra(palabra, anchoUtil))
            {
                if (actual.Length == 0)
                {
                    actual.Append(trozo);
                }
                else if (actual.Length + 1 + trozo.Length <= anchoUtil)
                {
                    actual.Append(' ').Append(trozo);
                }
                else
                {
                    lineas.Add(prefijo + actual);
                    actual.Clear().Append(trozo);
                }
            }
        }

        if (actual.Length > 0)
        {
            lineas.Add(prefijo + actual);
        }

        return lineas;
    }

    private static IEnumerable<string> PartirPalabra(string palabra, int ancho)
    {
        while (palabra.Length > ancho)
        {
            yield return palabra[..ancho];
            palabra = palabra[ancho..];
        }

        if (palabra.Length > 0)
        {
            yield return palabra;
        }
    }
}
