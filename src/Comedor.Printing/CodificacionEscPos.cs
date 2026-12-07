using System.Text;

namespace Comedor.Printing;

/// <summary>
/// Resuelve nombres de code page con alias habituales. En .NET, "ibm858" no es un
/// nombre reconocido (se llama "ibm00858" o "cp858"); la configuración puede usar
/// cualquiera de las formas y aquí se normaliza.
/// </summary>
public static class CodificacionEscPos
{
    static CodificacionEscPos()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static Encoding Obtener(string nombre)
    {
        return Obtener(nombre, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
    }

    public static Encoding Obtener(
        string nombre,
        EncoderFallback respaldoCodificacion,
        DecoderFallback respaldoDecodificacion)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new ArgumentException("El nombre del code page no puede estar vacío.", nameof(nombre));
        }

        foreach (var candidato in Candidatos(nombre))
        {
            try
            {
                return candidato is int numero
                    ? Encoding.GetEncoding(numero, respaldoCodificacion, respaldoDecodificacion)
                    : Encoding.GetEncoding((string)candidato, respaldoCodificacion, respaldoDecodificacion);
            }
            catch (ArgumentException)
            {
                // Se prueba el siguiente alias.
            }
        }

        throw new ArgumentException(
            $"El code page '{nombre}' no está disponible en este equipo. " +
            "Revise Printing:CodePage:EncodingName en appsettings.json.",
            nameof(nombre));
    }

    public static bool IntentarObtener(string nombre, out Encoding? codificacion)
    {
        try
        {
            codificacion = Obtener(nombre);
            return true;
        }
        catch (ArgumentException)
        {
            codificacion = null;
            return false;
        }
    }

    private static IEnumerable<object> Candidatos(string nombre)
    {
        yield return nombre;

        if (nombre.StartsWith("ibm", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(nombre[3..], out var numeroIbm))
        {
            yield return numeroIbm;
            yield return "cp" + numeroIbm;
            yield break;
        }

        if (nombre.StartsWith("cp", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(nombre[2..], out var numeroCp))
        {
            yield return numeroCp;
            yield return "ibm" + numeroCp;
            yield break;
        }

        if (int.TryParse(nombre, out var numero))
        {
            yield return numero;
        }
    }
}
