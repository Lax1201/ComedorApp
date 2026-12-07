using System.Globalization;
using System.Text;

namespace Comedor.Printing.Transports;

/// <summary>
/// Escenarios simulados por <see cref="FileTransport"/> para desarrollo sin hardware.
/// </summary>
public enum EscenarioTransporteArchivo
{
    Exito,
    Offline,
    SinPapel,
    Atasco,
    DesapareceSinError,
    QuedaEnCola,
    ErrorDuranteImpresion,
}

/// <summary>
/// Transporte de desarrollo: escribe el binario ESC/POS y una vista previa de texto.
/// No imprime. Permite simular estados para probar la cola y el monitor.
/// </summary>
public sealed class FileTransport : IPrinterTransport
{
    private sealed class TrabajoArchivo
    {
        public required string Id { get; init; }

        public DateTimeOffset CreadoEn { get; init; }

        public bool Cancelado { get; set; }
    }

    private readonly PrintingOptions _opciones;
    private readonly EscenarioTransporteArchivo _escenario;
    private readonly TimeProvider _reloj;
    private readonly object _candado = new();
    private readonly Dictionary<string, TrabajoArchivo> _trabajos = new(StringComparer.Ordinal);
    private long _contador;

    public FileTransport(
        PrintingOptions opciones,
        EscenarioTransporteArchivo escenario = EscenarioTransporteArchivo.Exito,
        TimeProvider? reloj = null)
    {
        ArgumentNullException.ThrowIfNull(opciones);

        if (string.IsNullOrWhiteSpace(opciones.DumpDirectory))
        {
            throw new ArgumentException("Printing:DumpDirectory no puede estar vacío.", nameof(opciones));
        }

        _opciones = opciones;
        _escenario = escenario;
        _reloj = reloj ?? TimeProvider.System;

        try
        {
            _ = CodificacionEscPos.Obtener(opciones.CodePage.EncodingName);
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException(
                $"El code page '{opciones.CodePage.EncodingName}' no está disponible para la vista previa.",
                nameof(opciones),
                ex);
        }
    }

    public string Directorio => _opciones.DumpDirectory;

    public async Task<TransportSubmitResult> SubmitAsync(byte[] data, string docName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(data);
        ct.ThrowIfCancellationRequested();

        var nombreSeguro = SanitizarNombre(docName);
        var marcaTiempo = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string id;
        string rutaBin;
        string rutaTxt;

        try
        {
            Directory.CreateDirectory(_opciones.DumpDirectory);

            lock (_candado)
            {
                _contador++;
                id = _contador.ToString(CultureInfo.InvariantCulture);
                var baseNombre = $"{marcaTiempo}_{nombreSeguro}_{id}";
                rutaBin = Path.Combine(_opciones.DumpDirectory, baseNombre + ".bin");
                rutaTxt = Path.Combine(_opciones.DumpDirectory, baseNombre + ".txt");
                _trabajos[id] = new TrabajoArchivo { Id = id, CreadoEn = _reloj.GetUtcNow() };
            }

            await File.WriteAllBytesAsync(rutaBin, data, ct).ConfigureAwait(false);

            var vistaPrevia = new StringBuilder()
                .AppendLine("Vista previa de Comedor.Printing (transporte File)")
                .AppendLine($"Documento: {docName}")
                .AppendLine($"Trabajo: {id}")
                .AppendLine($"Fecha: {DateTime.Now:dd/MM/yyyy HH:mm:ss}")
                .AppendLine($"Escenario: {_escenario}")
                .AppendLine($"Columnas: {_opciones.Columns}")
                .AppendLine($"Code page: ESC t {_opciones.CodePage.EscTId} / {_opciones.CodePage.EncodingName}")
                .AppendLine($"Bytes: {data.Length}")
                .AppendLine(new string('-', 48))
                .Append(EscPosPreview.Decodificar(data, _opciones.CodePage.EncodingName, anotarComandos: true))
                .ToString();

            await File.WriteAllTextAsync(rutaTxt, vistaPrevia, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct)
                .ConfigureAwait(false);

            return TransportSubmitResult.Exitoso(id, $"Volcado escrito en '{rutaBin}' y vista previa en '{rutaTxt}'.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return TransportSubmitResult.FalloAntesDeCrear(
                $"No se pudieron escribir los archivos de volcado en '{_opciones.DumpDirectory}': {ex.Message}");
        }
    }

    public Task<TransportJobStatus> GetJobStatusAsync(string transportJobId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        lock (_candado)
        {
            if (!_trabajos.TryGetValue(transportJobId, out var trabajo) || trabajo.Cancelado)
            {
                return Task.FromResult(TransportJobStatus.Ausente);
            }

            return Task.FromResult(EstadoSimulado(trabajo));
        }
    }

    public Task<bool> TryCancelJobAsync(string transportJobId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        lock (_candado)
        {
            if (!_trabajos.TryGetValue(transportJobId, out var trabajo) || trabajo.Cancelado)
            {
                return Task.FromResult(false);
            }

            if (_escenario == EscenarioTransporteArchivo.QuedaEnCola)
            {
                return Task.FromResult(false);
            }

            var estado = EstadoSimulado(trabajo);
            if (estado.Fase is TransportJobPhase.Imprimiendo or TransportJobPhase.Impreso or TransportJobPhase.Completo)
            {
                return Task.FromResult(false);
            }

            trabajo.Cancelado = true;
            return Task.FromResult(true);
        }
    }

    public Task<PrinterHealth> GetHealthAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var salud = _escenario switch
        {
            EscenarioTransporteArchivo.Offline => new PrinterHealth(
                PrinterHealthState.Offline,
                "Simulación: la impresora está apagada o desconectada."),
            EscenarioTransporteArchivo.SinPapel => new PrinterHealth(
                PrinterHealthState.SinPapel,
                "Simulación: la impresora no tiene papel.",
                0x00000010),
            EscenarioTransporteArchivo.Atasco => new PrinterHealth(
                PrinterHealthState.Atasco,
                "Simulación: hay un atasco de papel.",
                0x00000008),
            EscenarioTransporteArchivo.ErrorDuranteImpresion => new PrinterHealth(
                PrinterHealthState.Error,
                "Simulación: la impresora reporta un error durante la impresión.",
                0x00000002),
            _ => PrinterHealth.Normal("Simulación: impresora normal."),
        };

        return Task.FromResult(salud);
    }

    private TransportJobStatus EstadoSimulado(TrabajoArchivo trabajo)
    {
        var edad = _reloj.GetUtcNow() - trabajo.CreadoEn;

        return _escenario switch
        {
            EscenarioTransporteArchivo.Offline => new TransportJobStatus
            {
                Existe = true,
                Fase = TransportJobPhase.EnCola,
                Offline = true,
                RawFlags = 0x00000020,
                RawFlagsImpresora = 0x00000080,
            },
            EscenarioTransporteArchivo.SinPapel => new TransportJobStatus
            {
                Existe = true,
                Fase = TransportJobPhase.EnCola,
                SinPapel = true,
                RawFlags = 0x00000040,
                RawFlagsImpresora = 0x00000010,
            },
            EscenarioTransporteArchivo.Atasco => new TransportJobStatus
            {
                Existe = true,
                Fase = TransportJobPhase.EnCola,
                Atascado = true,
                RawFlags = 0x00000000,
                RawFlagsImpresora = 0x00000008,
            },
            EscenarioTransporteArchivo.DesapareceSinError => edad < TimeSpan.FromMilliseconds(400)
                ? EnCola()
                : TransportJobStatus.Ausente,
            EscenarioTransporteArchivo.QuedaEnCola => EnCola(),
            EscenarioTransporteArchivo.ErrorDuranteImpresion => edad < TimeSpan.FromMilliseconds(300)
                ? EnCola()
                : new TransportJobStatus
                {
                    Existe = true,
                    Fase = TransportJobPhase.Imprimiendo,
                    Error = true,
                    RawFlags = 0x00000012,
                    RawFlagsImpresora = 0x00000002,
                },
            _ => edad < TimeSpan.FromMilliseconds(250)
                ? EnCola()
                : edad < TimeSpan.FromMilliseconds(750)
                    ? new TransportJobStatus
                    {
                        Existe = true,
                        Fase = TransportJobPhase.Imprimiendo,
                        RawFlags = 0x00000010,
                    }
                    : new TransportJobStatus
                    {
                        Existe = true,
                        Fase = TransportJobPhase.Completo,
                        RawFlags = 0x00001080,
                    },
        };
    }

    private static TransportJobStatus EnCola()
    {
        return new TransportJobStatus
        {
            Existe = true,
            Fase = TransportJobPhase.EnCola,
            RawFlags = 0x00000008,
        };
    }

    private static string SanitizarNombre(string docName)
    {
        if (string.IsNullOrWhiteSpace(docName))
        {
            return "documento";
        }

        var caracteres = docName
            .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')
            .ToArray();
        var nombre = new string(caracteres).Trim('_');
        if (nombre.Length == 0)
        {
            nombre = "documento";
        }

        return nombre.Length > 40 ? nombre[..40] : nombre;
    }
}
