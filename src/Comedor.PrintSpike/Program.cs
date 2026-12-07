using System.Text;
using Comedor.Printing;
using Comedor.Printing.Transports;
using Microsoft.Extensions.Configuration;

namespace Comedor.PrintSpike;

internal static class Program
{
    private static readonly string[] ComandosDeImpresion =
    [
        "texto",
        "acentos",
        "ancho",
        "formato",
        "corte",
        "ticket",
        "reimpresion",
    ];

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "ayuda")
        {
            MostrarAyuda();
            return 0;
        }

        var comando = args[0].Trim().ToLowerInvariant();
        string? impresora = null;

        for (var i = 1; i < args.Length; i++)
        {
            var argumento = args[i];
            if (argumento == "--impresora")
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("Falta el nombre después de --impresora.");
                    return 1;
                }

                impresora = args[++i];
            }
            else if (argumento.StartsWith("--impresora=", StringComparison.OrdinalIgnoreCase))
            {
                impresora = argumento["--impresora=".Length..];
            }
            else
            {
                Console.Error.WriteLine($"Opción no reconocida: {argumento}");
                MostrarAyuda();
                return 1;
            }
        }

        var configuracion = ConfiguracionImpresion.Cargar();
        var opciones = configuracion.Opciones;

        if (!string.IsNullOrWhiteSpace(impresora))
        {
            opciones.PrinterName = impresora.Trim();
        }

        try
        {
            opciones.Validar();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"Configuración de impresión inválida: {ex.Message}");
            Console.Error.WriteLine("Revise la sección Printing de appsettings.json.");
            return 1;
        }

        Console.WriteLine("Comedor.PrintSpike — calibración de la AON PR-200");
        Console.WriteLine($"Transporte: {opciones.Transport}");
        Console.WriteLine($"Impresora: {opciones.PrinterName}");
        Console.WriteLine($"Columnas: {opciones.Columns} · Code page: ESC t {opciones.CodePage.EscTId} / {opciones.CodePage.EncodingName}");
        Console.WriteLine($"Corte: {(opciones.EnableCut ? opciones.CutCommandHex : "deshabilitado")} · Avance previo: {opciones.FeedLinesBeforeCut} líneas");
        if (configuracion.Archivos.Count > 0)
        {
            Console.WriteLine($"Configuración leída de: {string.Join(", ", configuracion.Archivos)}");
        }
        else
        {
            Console.WriteLine("Configuración leída de: valores por defecto (no se encontró appsettings.json).");
        }

        Console.WriteLine();

        try
        {
            if (comando == "listar")
            {
                return ListarImpresoras(opciones);
            }

            if (comando == "estado")
            {
                return await MostrarEstadoAsync(opciones);
            }

            if (comando == "bidireccional")
            {
                return await ProbarBidireccionalAsync(opciones);
            }

            if (!ComandosDeImpresion.Contains(comando, StringComparer.Ordinal))
            {
                Console.Error.WriteLine($"Comando no reconocido: {comando}");
                MostrarAyuda();
                return 1;
            }

            return await ImprimirAsync(comando, opciones);
        }
        catch (PlatformNotSupportedException ex)
        {
            Console.Error.WriteLine($"No disponible en este sistema: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            Console.Error.WriteLine(
                "Sugerencias: revise la conexión USB, el nombre exacto de la impresora con 'listar', " +
                "que el servicio Spooler esté iniciado y que la impresora esté encendida y con papel.");
            return 1;
        }
    }

    private static async Task<int> ImprimirAsync(string comando, PrintingOptions opciones)
    {
        var renderer = new TicketRenderer(opciones);
        byte[] datos;
        EscPosBuilder? builderParaAdvertencias = null;

        switch (comando)
        {
            case "texto":
                builderParaAdvertencias = CrearPruebaTexto(opciones);
                datos = builderParaAdvertencias.Construir();
                MostrarAdvertencias(builderParaAdvertencias.Advertencias);
                break;
            case "acentos":
                datos = renderer.PruebaAcentos();
                break;
            case "ancho":
                datos = renderer.PruebaAncho();
                break;
            case "formato":
                datos = renderer.PruebaFormato();
                break;
            case "corte":
                datos = renderer.PruebaCorte();
                break;
            case "ticket":
                datos = renderer.TicketCocinaEjemplo();
                break;
            case "reimpresion":
                datos = renderer.ReimpresionEjemplo();
                break;
            default:
                throw new InvalidOperationException($"Comando de impresión no implementado: {comando}");
        }

        Console.WriteLine($"Prueba '{comando}' generada: {datos.Length} bytes.");
        Console.WriteLine("Enviando al transporte...");

        var transporte = CrearTransporte(opciones);
        var monitor = PrintJobMonitor.DesdeOpciones(transporte, opciones);
        var envio = await monitor.EnviarConReintentosAsync(
            datos,
            $"Prueba {comando} {DateTime.Now:yyyyMMdd-HHmmss}",
            CancellationToken.None);

        Console.WriteLine($"Intentos de envío: {envio.Intentos}");

        if (!envio.Exito)
        {
            Console.Error.WriteLine($"No se pudo enviar el trabajo: {envio.Mensaje}");
            if (!string.IsNullOrWhiteSpace(envio.IdTransporte))
            {
                Console.Error.WriteLine(
                    $"El spooler alcanzó a crear el trabajo {envio.IdTransporte}; NO reenvíe automáticamente. " +
                    "Revise la cola de impresión de Windows antes de reintentar.");
            }

            Console.Error.WriteLine(
                "Sugerencias: confirme el nombre con 'listar', revise el cable USB, que la impresora esté encendida " +
                "y que el servicio Spooler de Windows esté iniciado.");
            return 1;
        }

        Console.WriteLine($"Trabajo aceptado por el spooler: id {envio.IdTransporte}");
        UltimoTrabajo.Guardar(envio.IdTransporte!);

        Console.WriteLine($"Siguiendo el trabajo hasta {opciones.JobTimeoutSeconds} s...");
        var resultado = await monitor.SeguirAsync(envio.IdTransporte!, CancellationToken.None);
        MostrarResultado(resultado);

        return resultado.Veredicto switch
        {
            PrintJobVerdict.Verificado => 0,
            PrintJobVerdict.Error => 2,
            _ => 3,
        };
    }

    private static EscPosBuilder CrearPruebaTexto(PrintingOptions opciones)
    {
        return new EscPosBuilder(opciones)
            .Inicializar()
            .CodePage(opciones.CodePage.EscTId)
            .Alinear(Alineacion.Centro)
            .Negrita(true)
            .Linea(opciones.StoreName)
            .Negrita(false)
            .Separador('-')
            .Linea("PRUEBA DE TEXTO")
            .Linea($"Fecha: {DateTime.Now:dd/MM/yyyy HH:mm:ss}")
            .Linea($"Code page: ESC t {opciones.CodePage.EscTId} / {opciones.CodePage.EncodingName}")
            .Linea("Si puede leer esta línea, la comunicación con la impresora funciona.")
            .Linea("ABC abc 0123456789")
            .Linea("Ñandú: áéíóú ñÑ ¿¡ üÜ")
            .Separador('-')
            .Alinear(Alineacion.Izquierda)
            .Avanzar(opciones.FeedLinesBeforeCut)
            .Cortar();
    }

    private static int ListarImpresoras(PrintingOptions opciones)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("El comando 'listar' solo está disponible en Windows.");
            return 1;
        }

        Console.WriteLine("Impresoras instaladas en Windows:");
        var transporte = new WindowsSpoolerTransport(opciones.PrinterName);
        var impresoras = transporte.ListarImpresoras();

        if (impresoras.Count == 0)
        {
            Console.WriteLine("No se encontró ninguna impresora instalada.");
            return 1;
        }

        foreach (var impresora in impresoras)
        {
            Console.WriteLine();
            Console.WriteLine($"  Nombre: {impresora.Nombre}");
            Console.WriteLine($"  Puerto: {impresora.Puerto}");
            Console.WriteLine($"  Driver: {impresora.Driver}");
            Console.WriteLine($"  Estado: {impresora.Estado} (0x{impresora.RawFlags:X8})");
        }

        Console.WriteLine();
        Console.WriteLine(
            "Anote el nombre exacto de la PR-200 y su puerto. Si aparece como USB00x, el spooler RAW es el camino esperado. " +
            "Si aparece como COMx, la prueba física dirá si hace falta un transporte serie en la Fase 2.");
        return 0;
    }

    private static async Task<int> MostrarEstadoAsync(PrintingOptions opciones)
    {
        var transporte = CrearTransporte(opciones);
        var ultimoTrabajo = UltimoTrabajo.Leer();

        Console.WriteLine($"Sondeando estado durante 30 s (cada 1 s). Último trabajo conocido: {ultimoTrabajo ?? "ninguno"}");
        Console.WriteLine("Presione Ctrl+C para terminar antes.");
        Console.WriteLine();

        for (var i = 1; i <= 30; i++)
        {
            PrinterHealth salud;
            try
            {
                salud = await transporte.GetHealthAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                salud = new PrinterHealth(PrinterHealthState.NoDisponible, $"Error al consultar salud: {ex.Message}");
            }

            Console.Write(
                $"[{DateTime.Now:HH:mm:ss}] Salud: {salud.Estado} · {salud.RawFlagsHex} · {salud.Detalle}");

            if (!string.IsNullOrWhiteSpace(ultimoTrabajo))
            {
                try
                {
                    var estado = await transporte.GetJobStatusAsync(ultimoTrabajo, CancellationToken.None);
                    if (estado.Existe)
                    {
                        Console.Write(
                            $" | Trabajo {ultimoTrabajo}: {estado.Fase}, trabajo {estado.RawFlagsHex}, impresora {estado.RawFlagsImpresoraHex}");
                        var banderas = new List<string>();
                        if (estado.Error)
                        {
                            banderas.Add("error");
                        }

                        if (estado.Offline)
                        {
                            banderas.Add("offline");
                        }

                        if (estado.SinPapel)
                        {
                            banderas.Add("sin papel");
                        }

                        if (estado.IntervencionUsuario)
                        {
                            banderas.Add("intervención");
                        }

                        if (estado.Atascado)
                        {
                            banderas.Add("atasco");
                        }

                        if (banderas.Count > 0)
                        {
                            Console.Write($" ({string.Join(", ", banderas)})");
                        }
                    }
                    else
                    {
                        Console.Write($" | Trabajo {ultimoTrabajo}: ya no existe en la cola");
                    }
                }
                catch (Exception ex)
                {
                    Console.Write($" | Trabajo {ultimoTrabajo}: error al consultar ({ex.Message})");
                }
            }

            Console.WriteLine();

            if (i < 30)
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        return 0;
    }

    private static async Task<int> ProbarBidireccionalAsync(PrintingOptions opciones)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("El comando 'bidireccional' solo está disponible en Windows.");
            return 1;
        }

        Console.WriteLine("Probando comunicación bidireccional con DLE EOT (10 04 01..04) y ReadPrinter...");
        Console.WriteLine("Este sondeo crea un trabajo RAW en el spooler; no debería imprimir texto.");
        var transporte = new WindowsSpoolerTransport(opciones.PrinterName);
        var resultados = await transporte.ProbarBidireccionalAsync(CancellationToken.None);

        foreach (var resultado in resultados)
        {
            var comando = resultado.Comando == 0 ? "(general)" : $"DLE EOT {resultado.Comando}";
            Console.WriteLine();
            Console.WriteLine($"  {comando}: {(resultado.Respondio ? "SÍ respondió" : "sin respuesta")}");
            Console.WriteLine($"  Mensaje: {resultado.Mensaje}");
            if (!string.IsNullOrWhiteSpace(resultado.RespuestaHex))
            {
                Console.WriteLine($"  Bytes: {resultado.RespuestaHex}");
            }
        }

        if (resultados.Any(r => r.Respondio))
        {
            Console.WriteLine();
            Console.WriteLine("La impresora respondió. Anote los bytes y el comando. La verificación ESC/POS bidireccional se implementará solo si el reporte lo justifica.");
        }
        else
        {
            Console.WriteLine();
            Console.WriteLine("Sin respuesta bidireccional. No es un problema: el diseño usa el estado del spooler. Anótelo en la calibración.");
        }

        return 0;
    }

    private static IPrinterTransport CrearTransporte(PrintingOptions opciones)
    {
        switch (opciones.Transport.Trim().ToLowerInvariant())
        {
            case "windowsspooler":
                if (!OperatingSystem.IsWindows())
                {
                    throw new PlatformNotSupportedException(
                        "El transporte WindowsSpooler requiere Windows. Configure Printing:Transport = \"File\" para desarrollo.");
                }

                return new WindowsSpoolerTransport(opciones.PrinterName);
            case "file":
                Console.WriteLine($"Transporte File: los volcados se escribirán en {opciones.DumpDirectory}");
                return new FileTransport(opciones);
            case "fake":
                Console.WriteLine("Transporte Fake: el trabajo se simula en memoria y no se imprime.");
                return new FakeTransport();
            default:
                throw new InvalidOperationException(
                    $"Transporte '{opciones.Transport}' no reconocido. Use WindowsSpooler, File o Fake.");
        }
    }

    private static void MostrarResultado(PrintJobResult resultado)
    {
        var etiqueta = resultado.Veredicto switch
        {
            PrintJobVerdict.Verificado => "VERIFICADO",
            PrintJobVerdict.Error => "ERROR",
            _ => "RESULTADO_INCIERTO",
        };

        Console.WriteLine();
        Console.WriteLine($"Resultado del monitor: {etiqueta}");
        Console.WriteLine(resultado.Mensaje);

        if (resultado.Observaciones.Count > 0)
        {
            Console.WriteLine("Observaciones:");
            foreach (var observacion in resultado.Observaciones)
            {
                Console.WriteLine($"  - {observacion}");
            }
        }
    }

    private static void MostrarAdvertencias(IReadOnlyList<string> advertencias)
    {
        if (advertencias.Count == 0)
        {
            return;
        }

        Console.WriteLine("Advertencias de codificación:");
        foreach (var advertencia in advertencias)
        {
            Console.WriteLine($"  - {advertencia}");
        }
    }

    private static void MostrarAyuda()
    {
        Console.WriteLine("Uso:");
        Console.WriteLine("  dotnet run --project src/Comedor.PrintSpike -- <comando> [--impresora \"<nombre>\"]");
        Console.WriteLine("  (o ejecute Comedor.PrintSpike.exe desde la carpeta publicada)");
        Console.WriteLine();
        Console.WriteLine("Comandos:");
        Console.WriteLine("  listar          Lista impresoras instaladas en Windows (nombre, puerto, driver, estado).");
        Console.WriteLine("  texto           Imprime una prueba de texto simple.");
        Console.WriteLine("  acentos         Imprime áéíóúñÑ¿¡üÜ con varios ESC t n para elegir code page.");
        Console.WriteLine("  ancho           Imprime una regla para medir columnas y ancho útil.");
        Console.WriteLine("  formato         Prueba negrita, doble tamaño y alineaciones.");
        Console.WriteLine("  corte           Prueba corte parcial, total y el comando configurado.");
        Console.WriteLine("  estado          Sondea 30 s la salud de la impresora y el último trabajo.");
        Console.WriteLine("  ticket          Ticket de cocina de ejemplo y seguimiento con el monitor.");
        Console.WriteLine("  reimpresion     Igual que ticket, con la marca REIMPRESIÓN.");
        Console.WriteLine("  bidireccional   Prueba DLE EOT con ReadPrinter (máx. unos segundos).");
        Console.WriteLine();
        Console.WriteLine("La sección Printing se lee de src/Comedor.Api/appsettings.json (o de ../api/appsettings.json si está publicado).");
        Console.WriteLine("También puede usar variables de entorno, por ejemplo: $env:Printing__PrinterName = \"AON PR-200\"");
    }
}
