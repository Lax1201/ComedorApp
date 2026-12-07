using System.Text;

namespace Comedor.Printing;

/// <summary>
/// Decodificador simple de los comandos que genera <see cref="EscPosBuilder"/>.
/// Sirve para la vista previa en texto de <c>FileTransport</c> y para pruebas.
/// No pretende interpretar todo ESC/POS.
/// </summary>
public static class EscPosPreview
{
    public static string Decodificar(byte[] datos, string nombreCodificacion, bool anotarComandos = false)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (!CodificacionEscPos.IntentarObtener(nombreCodificacion, out var codificacion) || codificacion is null)
        {
            codificacion = Encoding.Latin1;
        }

        var salida = new StringBuilder();
        var texto = new List<byte>();

        void VaciarTexto()
        {
            if (texto.Count == 0)
            {
                return;
            }

            salida.Append(codificacion.GetString(texto.ToArray()));
            texto.Clear();
        }

        void Anotar(string anotacion)
        {
            if (!anotarComandos)
            {
                return;
            }

            VaciarTexto();
            salida.Append("[[").Append(anotacion).Append("]]\n");
        }

        for (var i = 0; i < datos.Length;)
        {
            var b = datos[i];

            if (b == 0x1B)
            {
                if (i + 1 >= datos.Length)
                {
                    Anotar("ESC incompleto");
                    break;
                }

                var comando = datos[i + 1];
                switch (comando)
                {
                    case (byte)'@':
                        Anotar("ESC @: inicializar");
                        i += 2;
                        break;
                    case (byte)'a' when i + 2 < datos.Length:
                        Anotar($"ESC a {datos[i + 2]}: alineación");
                        i += 3;
                        break;
                    case (byte)'E' when i + 2 < datos.Length:
                        Anotar(datos[i + 2] != 0 ? "ESC E 1: negrita activada" : "ESC E 0: negrita desactivada");
                        i += 3;
                        break;
                    case (byte)'t' when i + 2 < datos.Length:
                        Anotar($"ESC t {datos[i + 2]}: code page");
                        i += 3;
                        break;
                    case (byte)'d' when i + 2 < datos.Length:
                        Anotar($"ESC d {datos[i + 2]}: avance");
                        i += 3;
                        break;
                    case (byte)'J' when i + 2 < datos.Length:
                        Anotar($"ESC J {datos[i + 2]}: avance");
                        i += 3;
                        break;
                    default:
                        Anotar($"ESC 0x{comando:X2}");
                        i += 2;
                        break;
                }

                continue;
            }

            if (b == 0x1D)
            {
                if (i + 1 >= datos.Length)
                {
                    Anotar("GS incompleto");
                    break;
                }

                var comando = datos[i + 1];
                if (comando == (byte)'!' && i + 2 < datos.Length)
                {
                    Anotar($"GS ! 0x{datos[i + 2]:X2}: tamaño");
                    i += 3;
                    continue;
                }

                if (comando == (byte)'V')
                {
                    if (i + 2 >= datos.Length)
                    {
                        Anotar("GS V incompleto");
                        break;
                    }

                    var modo = datos[i + 2];
                    if (modo is 65 or 66 or 97 or 98 && i + 3 < datos.Length)
                    {
                        Anotar($"GS V 0x{modo:X2} {datos[i + 3]:X2}: corte con avance");
                        i += 4;
                    }
                    else
                    {
                        Anotar($"GS V 0x{modo:X2}: corte");
                        i += 3;
                    }

                    continue;
                }

                Anotar($"GS 0x{comando:X2}");
                i += 2;
                continue;
            }

            if (b == 0x0A)
            {
                VaciarTexto();
                salida.Append('\n');
                i++;
                continue;
            }

            if (b == 0x0D)
            {
                i++;
                continue;
            }

            if (b < 0x20)
            {
                Anotar($"control 0x{b:X2}");
                i++;
                continue;
            }

            texto.Add(b);
            i++;
        }

        VaciarTexto();
        return salida.ToString();
    }
}
