using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Comedor.Printing.Transports;

/// <summary>Resultado de un intento de lectura bidireccional ESC/POS (DLE EOT).</summary>
public sealed record ResultadoSondeoBidireccional(
    int Comando,
    bool Respondio,
    string RespuestaHex,
    string Mensaje);

/// <summary>
/// Transporte de producción para Windows: envía ESC/POS crudo al spooler con
/// datatype RAW y consulta trabajos/estado mediante winspool.drv.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSpoolerTransport : IPrinterTransport
{
    private const string Dll = "winspool.drv";
    private const uint JobControlDelete = 2;
    private const uint PrinterEnumLocal = 0x00000002;
    private const uint PrinterEnumConnections = 0x00000004;
    private const int ErrorAccesoDenegado = 5;
    private const int ErrorParametroInvalido = 87;
    private const int ErrorBufferInsuficiente = 122;
    private const int ErrorRpcNoDisponible = 1722;
    private const int ErrorNombreImpresoraInvalido = 1801;

    private const uint JobStatusDeleting = 0x00000004;
    private const uint JobStatusError = 0x00000002;
    private const uint JobStatusSpooling = 0x00000008;
    private const uint JobStatusPrinting = 0x00000010;
    private const uint JobStatusOffline = 0x00000020;
    private const uint JobStatusPaperOut = 0x00000040;
    private const uint JobStatusPrinted = 0x00000080;
    private const uint JobStatusDeleted = 0x00000100;
    private const uint JobStatusUserIntervention = 0x00000400;
    private const uint JobStatusComplete = 0x00001000;

    private const uint PrinterStatusPaused = 0x00000001;
    private const uint PrinterStatusError = 0x00000002;
    private const uint PrinterStatusPendingDeletion = 0x00000004;
    private const uint PrinterStatusPaperJam = 0x00000008;
    private const uint PrinterStatusPaperOut = 0x00000010;
    private const uint PrinterStatusPaperProblem = 0x00000040;
    private const uint PrinterStatusOffline = 0x00000080;
    private const uint PrinterStatusBusy = 0x00000200;
    private const uint PrinterStatusPrinting = 0x00000400;
    private const uint PrinterStatusNotAvailable = 0x00001000;
    private const uint PrinterStatusWarmingUp = 0x00010000;
    private const uint PrinterStatusUserIntervention = 0x00100000;
    private const uint PrinterStatusOutOfMemory = 0x00200000;
    private const uint PrinterStatusDoorOpen = 0x00400000;
    private const uint PrinterStatusServerUnknown = 0x00800000;
    private const uint PrinterStatusNoToner = 0x00040000;

    private readonly string _nombreImpresora;
    private readonly TimeSpan _tiempoLimiteEnvio;
    private readonly TimeSpan _tiempoLimiteConsulta;
    private readonly TimeSpan _tiempoLimiteSalud;
    private readonly TimeSpan _tiempoLimiteBidireccional;

    public WindowsSpoolerTransport(
        string nombreImpresora,
        TimeSpan? tiempoLimiteEnvio = null,
        TimeSpan? tiempoLimiteConsulta = null,
        TimeSpan? tiempoLimiteSalud = null,
        TimeSpan? tiempoLimiteBidireccional = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "WindowsSpoolerTransport solo funciona en Windows. Use FileTransport para desarrollo en otro sistema.");
        }

        if (string.IsNullOrWhiteSpace(nombreImpresora))
        {
            throw new ArgumentException("El nombre de la impresora no puede estar vacío.", nameof(nombreImpresora));
        }

        _nombreImpresora = nombreImpresora;
        _tiempoLimiteEnvio = tiempoLimiteEnvio ?? TimeSpan.FromSeconds(20);
        _tiempoLimiteConsulta = tiempoLimiteConsulta ?? TimeSpan.FromSeconds(5);
        _tiempoLimiteSalud = tiempoLimiteSalud ?? TimeSpan.FromSeconds(5);
        _tiempoLimiteBidireccional = tiempoLimiteBidireccional ?? TimeSpan.FromSeconds(10);
    }

    public string NombreImpresora => _nombreImpresora;

    public async Task<TransportSubmitResult> SubmitAsync(byte[] data, string docName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(data);

        var nombreDocumento = string.IsNullOrWhiteSpace(docName) ? "Comanda" : docName;
        try
        {
            var tarea = Task.Run(() => EnviarCore(data, nombreDocumento), CancellationToken.None);
            return await tarea.WaitAsync(_tiempoLimiteEnvio, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return TransportSubmitResult.FalloTrasCrear(
                null,
                $"El spooler no respondió en {_tiempoLimiteEnvio.TotalSeconds:0} s. " +
                "No se puede saber si el trabajo llegó a crearse; no reenvíe automáticamente. Revise la cola de impresión.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return TransportSubmitResult.FalloTrasCrear(
                null,
                $"Error inesperado al enviar al spooler: {ex.Message}. No reenvíe automáticamente.");
        }
    }

    public async Task<TransportJobStatus> GetJobStatusAsync(string transportJobId, CancellationToken ct)
    {
        if (!uint.TryParse(transportJobId, out var idTrabajo) || idTrabajo == 0)
        {
            return TransportJobStatus.Ausente;
        }

        try
        {
            var tarea = Task.Run(() => ConsultarTrabajoCore(idTrabajo), CancellationToken.None);
            return await tarea.WaitAsync(_tiempoLimiteConsulta, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return new TransportJobStatus { Existe = true, Fase = TransportJobPhase.Desconocida };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return new TransportJobStatus { Existe = true, Fase = TransportJobPhase.Desconocida };
        }
    }

    public async Task<bool> TryCancelJobAsync(string transportJobId, CancellationToken ct)
    {
        if (!uint.TryParse(transportJobId, out var idTrabajo) || idTrabajo == 0)
        {
            return false;
        }

        try
        {
            var tarea = Task.Run(() => CancelarCore(idTrabajo), CancellationToken.None);
            return await tarea.WaitAsync(_tiempoLimiteConsulta, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    public async Task<PrinterHealth> GetHealthAsync(CancellationToken ct)
    {
        try
        {
            var tarea = Task.Run(ConsultarSaludCore, CancellationToken.None);
            return await tarea.WaitAsync(_tiempoLimiteSalud, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return new PrinterHealth(
                PrinterHealthState.NoDisponible,
                $"El spooler no respondió en {_tiempoLimiteSalud.TotalSeconds:0} s al consultar la impresora.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new PrinterHealth(
                PrinterHealthState.Error,
                $"Error inesperado al consultar la impresora: {ex.Message}");
        }
    }

    /// <summary>Lista las impresoras instaladas (nombre, puerto, driver y estado).</summary>
    public IReadOnlyList<ImpresoraInstalada> ListarImpresoras()
    {
        uint necesarios = 0;
        uint devueltas = 0;
        _ = EnumPrinters(
            PrinterEnumLocal | PrinterEnumConnections,
            null,
            2,
            IntPtr.Zero,
            0,
            out necesarios,
            out devueltas);

        if (necesarios == 0)
        {
            var error = Marshal.GetLastWin32Error();
            if (error == 0)
            {
                return [];
            }

            throw new Win32Exception(
                error,
                $"No se pudo enumerar las impresoras instaladas (error {error}). " +
                "Verifique que el servicio Spooler de Windows esté iniciado.");
        }

        var memoria = Marshal.AllocHGlobal((int)necesarios);
        try
        {
            if (!EnumPrinters(
                    PrinterEnumLocal | PrinterEnumConnections,
                    null,
                    2,
                    memoria,
                    necesarios,
                    out _,
                    out devueltas))
            {
                var error = Marshal.GetLastWin32Error();
                throw new Win32Exception(
                    error,
                    $"No se pudo enumerar las impresoras instaladas (error {error}).");
            }

            var tamano = Marshal.SizeOf<PRINTER_INFO_2>();
            var lista = new List<ImpresoraInstalada>((int)devueltas);
            for (var i = 0; i < devueltas; i++)
            {
                var puntero = IntPtr.Add(memoria, i * tamano);
                var info = Marshal.PtrToStructure<PRINTER_INFO_2>(puntero);
                if (info is null)
                {
                    continue;
                }

                var (estado, _) = InterpretarEstadoImpresora(info.Status, info.cJobs);
                lista.Add(new ImpresoraInstalada(
                    info.pPrinterName ?? "(sin nombre)",
                    info.pPortName ?? "(sin puerto)",
                    info.pDriverName ?? "(sin driver)",
                    NombreEstadoSalud(estado),
                    info.Status));
            }

            return lista;
        }
        finally
        {
            Marshal.FreeHGlobal(memoria);
        }
    }

    /// <summary>
    /// Prueba DLE EOT (10 04 01..04) con ReadPrinter. No asume que la impresora
    /// soporte comunicación bidireccional: informa lo que responda o si no responde.
    /// </summary>
    public async Task<IReadOnlyList<ResultadoSondeoBidireccional>> ProbarBidireccionalAsync(CancellationToken ct)
    {
        try
        {
            var tarea = Task.Run(SondeoBidireccionalCore, CancellationToken.None);
            return await tarea.WaitAsync(_tiempoLimiteBidireccional, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return
            [
                new ResultadoSondeoBidireccional(
                    0,
                    false,
                    string.Empty,
                    $"La prueba bidireccional no terminó en {_tiempoLimiteBidireccional.TotalSeconds:0} s. " +
                    "ReadPrinter probablemente se quedó esperando; la impresora no parece soportar esta vía."),
            ];
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return
            [
                new ResultadoSondeoBidireccional(0, false, string.Empty, $"Error: {ex.Message}"),
            ];
        }
    }

    private TransportSubmitResult EnviarCore(byte[] datos, string nombreDocumento)
    {
        IntPtr impresora = IntPtr.Zero;
        uint idTrabajo = 0;
        var documentoIniciado = false;
        var paginaIniciada = false;

        try
        {
            if (!OpenPrinter(_nombreImpresora, out impresora, IntPtr.Zero))
            {
                var error = Marshal.GetLastWin32Error();
                return TransportSubmitResult.FalloAntesDeCrear(DescribirErrorApertura(error));
            }

            var documento = new DOC_INFO_1
            {
                pDocName = nombreDocumento,
                pOutputFile = null,
                pDatatype = "RAW",
            };

            idTrabajo = StartDocPrinter(impresora, 1, documento);
            if (idTrabajo == 0)
            {
                var error = Marshal.GetLastWin32Error();
                return TransportSubmitResult.FalloAntesDeCrear(
                    $"No se pudo crear el trabajo en el spooler (error {error}: {MensajeWin32(error)}). " +
                    "No se envió nada a la impresora.");
            }

            documentoIniciado = true;

            if (!StartPagePrinter(impresora))
            {
                var error = Marshal.GetLastWin32Error();
                return TransportSubmitResult.FalloTrasCrear(
                    idTrabajo.ToString(),
                    $"El spooler creó el trabajo {idTrabajo}, pero no pudo iniciar la página (error {error}: {MensajeWin32(error)}). " +
                    "No reenvíe automáticamente.");
            }

            paginaIniciada = true;

            if (!WritePrinter(impresora, datos, datos.Length, out var escritos))
            {
                var error = Marshal.GetLastWin32Error();
                return TransportSubmitResult.FalloTrasCrear(
                    idTrabajo.ToString(),
                    $"WritePrinter falló para el trabajo {idTrabajo} (error {error}: {MensajeWin32(error)}). " +
                    "Pudo haberse impreso parcialmente; no reenvíe automáticamente.");
            }

            if (escritos != datos.Length)
            {
                return TransportSubmitResult.FalloTrasCrear(
                    idTrabajo.ToString(),
                    $"Solo se escribieron {escritos} de {datos.Length} bytes del trabajo {idTrabajo}. " +
                    "Pudo haberse impreso parcialmente; no reenvíe automáticamente.");
            }

            var finPagina = EndPagePrinter(impresora);
            paginaIniciada = false;
            var errorFinPagina = finPagina ? 0 : Marshal.GetLastWin32Error();

            var finDocumento = EndDocPrinter(impresora);
            documentoIniciado = false;
            var errorFinDocumento = finDocumento ? 0 : Marshal.GetLastWin32Error();

            if (!finPagina || !finDocumento)
            {
                return TransportSubmitResult.FalloTrasCrear(
                    idTrabajo.ToString(),
                    $"El spooler aceptó los datos del trabajo {idTrabajo}, pero no pudo finalizarlo " +
                    $"(EndPage: {errorFinPagina}, EndDoc: {errorFinDocumento}). No reenvíe automáticamente.");
            }

            return TransportSubmitResult.Exitoso(
                idTrabajo.ToString(),
                $"El spooler aceptó el trabajo {idTrabajo}. Esto no confirma que se haya impreso.");
        }
        catch (Exception ex)
        {
            return idTrabajo == 0
                ? TransportSubmitResult.FalloAntesDeCrear($"Error inesperado al crear el trabajo: {ex.Message}")
                : TransportSubmitResult.FalloTrasCrear(
                    idTrabajo.ToString(),
                    $"Error inesperado con el trabajo {idTrabajo}: {ex.Message}. No reenvíe automáticamente.");
        }
        finally
        {
            if (paginaIniciada)
            {
                _ = EndPagePrinter(impresora);
            }

            if (documentoIniciado)
            {
                _ = EndDocPrinter(impresora);
            }

            if (impresora != IntPtr.Zero)
            {
                _ = ClosePrinter(impresora);
            }
        }
    }

    private TransportJobStatus ConsultarTrabajoCore(uint idTrabajo)
    {
        IntPtr impresora = IntPtr.Zero;
        try
        {
            if (!OpenPrinter(_nombreImpresora, out impresora, IntPtr.Zero))
            {
                return new TransportJobStatus { Existe = true, Fase = TransportJobPhase.Desconocida };
            }

            var (info, errorJob) = ObtenerInfoJob(impresora, idTrabajo);
            if (info is null)
            {
                if (errorJob == ErrorParametroInvalido)
                {
                    return TransportJobStatus.Ausente;
                }

                return new TransportJobStatus { Existe = true, Fase = TransportJobPhase.Desconocida };
            }

            var (infoImpresora, _) = ObtenerInfoImpresora(impresora);
            var flagsImpresora = infoImpresora?.Status ?? 0;

            var fase = MapearFase(info.Status);
            var flagsEfectivas = info.Status;
            var atascado = false;

            if (fase is TransportJobPhase.EnCola or TransportJobPhase.Imprimiendo or TransportJobPhase.Desconocida)
            {
                if ((flagsImpresora & PrinterStatusPaperJam) != 0)
                {
                    atascado = true;
                }

                if ((flagsImpresora & (PrinterStatusOffline | PrinterStatusNotAvailable | PrinterStatusServerUnknown)) != 0)
                {
                    flagsEfectivas |= JobStatusOffline;
                }

                if ((flagsImpresora & (PrinterStatusPaperOut | PrinterStatusPaperProblem)) != 0)
                {
                    flagsEfectivas |= JobStatusPaperOut;
                }

                if ((flagsImpresora & (PrinterStatusError | PrinterStatusNoToner | PrinterStatusOutOfMemory)) != 0)
                {
                    flagsEfectivas |= JobStatusError;
                }

                if ((flagsImpresora & (PrinterStatusDoorOpen | PrinterStatusUserIntervention)) != 0)
                {
                    flagsEfectivas |= JobStatusUserIntervention;
                }
            }

            return new TransportJobStatus
            {
                Existe = true,
                Fase = fase,
                Error = (flagsEfectivas & JobStatusError) != 0,
                Offline = (flagsEfectivas & JobStatusOffline) != 0,
                SinPapel = (flagsEfectivas & JobStatusPaperOut) != 0,
                IntervencionUsuario = (flagsEfectivas & JobStatusUserIntervention) != 0,
                Atascado = atascado,
                RawFlags = info.Status,
                RawFlagsImpresora = flagsImpresora,
            };
        }
        finally
        {
            if (impresora != IntPtr.Zero)
            {
                _ = ClosePrinter(impresora);
            }
        }
    }

    private bool CancelarCore(uint idTrabajo)
    {
        IntPtr impresora = IntPtr.Zero;
        try
        {
            if (!OpenPrinter(_nombreImpresora, out impresora, IntPtr.Zero))
            {
                return false;
            }

            return SetJob(impresora, idTrabajo, 0, IntPtr.Zero, JobControlDelete);
        }
        finally
        {
            if (impresora != IntPtr.Zero)
            {
                _ = ClosePrinter(impresora);
            }
        }
    }

    private PrinterHealth ConsultarSaludCore()
    {
        IntPtr impresora = IntPtr.Zero;
        try
        {
            if (!OpenPrinter(_nombreImpresora, out impresora, IntPtr.Zero))
            {
                var error = Marshal.GetLastWin32Error();
                return error switch
                {
                    ErrorNombreImpresoraInvalido => new PrinterHealth(
                        PrinterHealthState.NoEncontrada,
                        $"No se encontró la impresora '{_nombreImpresora}'. " +
                        "Verifique el nombre con el comando 'listar' y que esté instalada para todos los usuarios, no solo para el usuario actual."),
                    ErrorAccesoDenegado => new PrinterHealth(
                        PrinterHealthState.NoDisponible,
                        $"Windows negó el acceso a la impresora '{_nombreImpresora}' (error 5). " +
                        "Si la API corre como servicio, verifique que la impresora esté instalada para todos los usuarios."),
                    ErrorRpcNoDisponible => new PrinterHealth(
                        PrinterHealthState.NoDisponible,
                        "El servicio Spooler de Windows no está disponible (error 1722). " +
                        "Inícielo con 'Start-Service Spooler' o reinicie el equipo."),
                    _ => new PrinterHealth(
                        PrinterHealthState.NoDisponible,
                        $"No se pudo abrir la impresora '{_nombreImpresora}' (error {error}: {MensajeWin32(error)})."),
                };
            }

            var (info, errorImpresora) = ObtenerInfoImpresora(impresora);
            if (info is null)
            {
                return new PrinterHealth(
                    PrinterHealthState.Error,
                    $"No se pudo leer el estado de la impresora '{_nombreImpresora}' " +
                    $"(error {errorImpresora}: {MensajeWin32(errorImpresora)}).");
            }

            var (estado, detalle) = InterpretarEstadoImpresora(info.Status, info.cJobs);
            return new PrinterHealth(estado, detalle, info.Status);
        }
        finally
        {
            if (impresora != IntPtr.Zero)
            {
                _ = ClosePrinter(impresora);
            }
        }
    }

    private IReadOnlyList<ResultadoSondeoBidireccional> SondeoBidireccionalCore()
    {
        var resultados = new List<ResultadoSondeoBidireccional>();
        IntPtr impresora = IntPtr.Zero;
        var documentoIniciado = false;
        var paginaIniciada = false;

        try
        {
            if (!OpenPrinter(_nombreImpresora, out impresora, IntPtr.Zero))
            {
                var error = Marshal.GetLastWin32Error();
                resultados.Add(new ResultadoSondeoBidireccional(0, false, string.Empty, DescribirErrorApertura(error)));
                return resultados;
            }

            var documento = new DOC_INFO_1
            {
                pDocName = "Sondeo bidireccional ESC/POS",
                pOutputFile = null,
                pDatatype = "RAW",
            };

            var idTrabajo = StartDocPrinter(impresora, 1, documento);
            if (idTrabajo == 0)
            {
                var error = Marshal.GetLastWin32Error();
                resultados.Add(new ResultadoSondeoBidireccional(
                    0,
                    false,
                    string.Empty,
                    $"No se pudo crear el trabajo de sondeo (error {error}: {MensajeWin32(error)})."));
                return resultados;
            }

            documentoIniciado = true;

            if (!StartPagePrinter(impresora))
            {
                var error = Marshal.GetLastWin32Error();
                resultados.Add(new ResultadoSondeoBidireccional(
                    0,
                    false,
                    string.Empty,
                    $"No se pudo iniciar la página del sondeo (error {error}: {MensajeWin32(error)})."));
                return resultados;
            }

            paginaIniciada = true;

            foreach (var comando in new[] { 1, 2, 3, 4 })
            {
                var bytes = new byte[] { 0x10, 0x04, (byte)comando };
                if (!WritePrinter(impresora, bytes, bytes.Length, out var escritos) || escritos != bytes.Length)
                {
                    var error = Marshal.GetLastWin32Error();
                    resultados.Add(new ResultadoSondeoBidireccional(
                        comando,
                        false,
                        string.Empty,
                        $"No se pudo escribir DLE EOT {comando} (error {error}: {MensajeWin32(error)})."));
                    continue;
                }

                var buffer = new byte[256];
                var lectura = Task.Run(() =>
                {
                    var ok = ReadPrinter(impresora, buffer, buffer.Length, out var leidos);
                    return (Correcto: ok, Leidos: leidos, Error: ok ? 0 : Marshal.GetLastWin32Error());
                });

                if (!lectura.Wait(TimeSpan.FromMilliseconds(1500)))
                {
                    resultados.Add(new ResultadoSondeoBidireccional(
                        comando,
                        false,
                        string.Empty,
                        "ReadPrinter no retornó en 1.5 s; la impresora no respondió a DLE EOT."));
                    break;
                }

                var (correcto, leidos, errorLectura) = lectura.Result;
                if (!correcto)
                {
                    resultados.Add(new ResultadoSondeoBidireccional(
                        comando,
                        false,
                        string.Empty,
                        $"ReadPrinter falló (error {errorLectura}: {MensajeWin32(errorLectura)})."));
                    continue;
                }

                if (leidos <= 0)
                {
                    resultados.Add(new ResultadoSondeoBidireccional(
                        comando,
                        false,
                        string.Empty,
                        "ReadPrinter no devolvió bytes."));
                    continue;
                }

                resultados.Add(new ResultadoSondeoBidireccional(
                    comando,
                    true,
                    Convert.ToHexString(buffer, 0, leidos),
                    $"Respuesta de {leidos} byte(s)."));
            }
        }
        catch (Exception ex)
        {
            resultados.Add(new ResultadoSondeoBidireccional(0, false, string.Empty, $"Error: {ex.Message}"));
        }
        finally
        {
            if (paginaIniciada)
            {
                _ = EndPagePrinter(impresora);
            }

            if (documentoIniciado)
            {
                _ = EndDocPrinter(impresora);
            }

            if (impresora != IntPtr.Zero)
            {
                _ = ClosePrinter(impresora);
            }
        }

        return resultados;
    }

    private static (JOB_INFO_1? Info, int Error) ObtenerInfoJob(IntPtr impresora, uint idTrabajo)
    {
        for (var intento = 0; intento < 2; intento++)
        {
            _ = GetJob(impresora, idTrabajo, 1, IntPtr.Zero, 0, out var necesarios);
            var error = Marshal.GetLastWin32Error();
            if (necesarios <= 0)
            {
                return (null, error);
            }

            var memoria = Marshal.AllocHGlobal(necesarios);
            try
            {
                if (GetJob(impresora, idTrabajo, 1, memoria, necesarios, out _))
                {
                    return (Marshal.PtrToStructure<JOB_INFO_1>(memoria), 0);
                }

                error = Marshal.GetLastWin32Error();
                if (error != ErrorBufferInsuficiente)
                {
                    return (null, error);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(memoria);
            }
        }

        return (null, ErrorBufferInsuficiente);
    }

    private static (PRINTER_INFO_2? Info, int Error) ObtenerInfoImpresora(IntPtr impresora)
    {
        for (var intento = 0; intento < 2; intento++)
        {
            _ = GetPrinter(impresora, 2, IntPtr.Zero, 0, out var necesarios);
            var error = Marshal.GetLastWin32Error();
            if (necesarios == 0)
            {
                return (null, error);
            }

            var memoria = Marshal.AllocHGlobal((int)necesarios);
            try
            {
                if (GetPrinter(impresora, 2, memoria, necesarios, out _))
                {
                    return (Marshal.PtrToStructure<PRINTER_INFO_2>(memoria), 0);
                }

                error = Marshal.GetLastWin32Error();
                if (error != ErrorBufferInsuficiente)
                {
                    return (null, error);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(memoria);
            }
        }

        return (null, ErrorBufferInsuficiente);
    }

    private static TransportJobPhase MapearFase(uint flags)
    {
        if ((flags & (JobStatusDeleted | JobStatusDeleting)) != 0)
        {
            return TransportJobPhase.Eliminado;
        }

        if ((flags & JobStatusComplete) != 0)
        {
            return TransportJobPhase.Completo;
        }

        if ((flags & JobStatusPrinted) != 0)
        {
            return TransportJobPhase.Impreso;
        }

        if ((flags & JobStatusPrinting) != 0)
        {
            return TransportJobPhase.Imprimiendo;
        }

        if ((flags & JobStatusSpooling) != 0)
        {
            return TransportJobPhase.EnCola;
        }

        return TransportJobPhase.EnCola;
    }

    private static (PrinterHealthState Estado, string Detalle) InterpretarEstadoImpresora(uint flags, uint trabajosEnCola)
    {
        var notas = new List<string>();
        if ((flags & PrinterStatusPaperJam) != 0)
        {
            notas.Add("atasco de papel");
        }

        if ((flags & PrinterStatusDoorOpen) != 0)
        {
            notas.Add("tapa abierta");
        }

        if ((flags & PrinterStatusPaperOut) != 0)
        {
            notas.Add("sin papel");
        }

        if ((flags & PrinterStatusPaperProblem) != 0)
        {
            notas.Add("problema de papel");
        }

        if ((flags & PrinterStatusOffline) != 0)
        {
            notas.Add("offline");
        }

        if ((flags & PrinterStatusNotAvailable) != 0)
        {
            notas.Add("no disponible");
        }

        if ((flags & PrinterStatusServerUnknown) != 0)
        {
            notas.Add("servidor desconocido");
        }

        if ((flags & PrinterStatusPendingDeletion) != 0)
        {
            notas.Add("pendiente de eliminación");
        }

        if ((flags & PrinterStatusError) != 0)
        {
            notas.Add("error");
        }

        if ((flags & PrinterStatusUserIntervention) != 0)
        {
            notas.Add("requiere intervención del usuario");
        }

        if ((flags & PrinterStatusNoToner) != 0)
        {
            notas.Add("sin tóner");
        }

        if ((flags & PrinterStatusOutOfMemory) != 0)
        {
            notas.Add("sin memoria");
        }

        if ((flags & PrinterStatusPaused) != 0)
        {
            notas.Add("pausada");
        }

        if ((flags & (PrinterStatusBusy | PrinterStatusPrinting | PrinterStatusWarmingUp)) != 0)
        {
            notas.Add("ocupada o imprimiendo");
        }

        PrinterHealthState estado;
        if ((flags & PrinterStatusPaperJam) != 0)
        {
            estado = PrinterHealthState.Atasco;
        }
        else if ((flags & PrinterStatusDoorOpen) != 0)
        {
            estado = PrinterHealthState.TapaAbierta;
        }
        else if ((flags & (PrinterStatusPaperOut | PrinterStatusPaperProblem)) != 0)
        {
            estado = PrinterHealthState.SinPapel;
        }
        else if ((flags & PrinterStatusOffline) != 0)
        {
            estado = PrinterHealthState.Offline;
        }
        else if ((flags & (PrinterStatusNotAvailable | PrinterStatusServerUnknown | PrinterStatusPendingDeletion)) != 0)
        {
            estado = PrinterHealthState.NoDisponible;
        }
        else if ((flags & (PrinterStatusError | PrinterStatusUserIntervention | PrinterStatusNoToner | PrinterStatusOutOfMemory | PrinterStatusPaused)) != 0)
        {
            estado = PrinterHealthState.Error;
        }
        else
        {
            estado = PrinterHealthState.Ok;
        }

        var descripcion = notas.Count == 0
            ? "Impresora disponible, sin banderas de error."
            : "La impresora informa: " + string.Join(", ", notas) + ".";
        var detalle = $"{descripcion} Trabajos en cola: {trabajosEnCola}. Banderas crudas: 0x{flags:X8}.";
        return (estado, detalle);
    }

    private static string NombreEstadoSalud(PrinterHealthState estado)
    {
        return estado switch
        {
            PrinterHealthState.Ok => "Ok",
            PrinterHealthState.Offline => "Offline",
            PrinterHealthState.SinPapel => "Sin papel",
            PrinterHealthState.TapaAbierta => "Tapa abierta",
            PrinterHealthState.Atasco => "Atasco",
            PrinterHealthState.Error => "Error",
            PrinterHealthState.NoDisponible => "No disponible",
            PrinterHealthState.NoEncontrada => "No encontrada",
            _ => "Desconocida",
        };
    }

    private string DescribirErrorApertura(int error)
    {
        return error switch
        {
            ErrorNombreImpresoraInvalido => $"No existe una impresora instalada llamada '{_nombreImpresora}'. " +
                                           "Use el comando 'listar' para ver el nombre exacto.",
            ErrorAccesoDenegado => $"Windows negó el acceso a la impresora '{_nombreImpresora}' (error 5). " +
                                   "Si la API corre como servicio, verifique que la impresora esté instalada para todos los usuarios.",
            ErrorRpcNoDisponible => "El servicio Spooler de Windows no está disponible (error 1722). " +
                                    "Inícielo con 'Start-Service Spooler' o reinicie el equipo.",
            _ => $"No se pudo abrir la impresora '{_nombreImpresora}' (error {error}: {MensajeWin32(error)}).",
        };
    }

    private static string MensajeWin32(int error)
    {
        return error == 0 ? "sin detalle" : new Win32Exception(error).Message;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class DOC_INFO_1
    {
        public string? pDocName;
        public string? pOutputFile;
        public string? pDatatype;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class JOB_INFO_1
    {
        public uint JobId;
        public string? pPrinterName;
        public string? pMachineName;
        public string? pUserName;
        public string? pDocument;
        public string? pDatatype;
        public string? pStatus;
        public uint Status;
        public uint Priority;
        public uint Position;
        public uint TotalPages;
        public uint PagesPrinted;
        public SYSTEMTIME_NATIVE Submitted;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class PRINTER_INFO_2
    {
        public string? pServerName;
        public string? pPrinterName;
        public string? pShareName;
        public string? pPortName;
        public string? pDriverName;
        public string? pComment;
        public string? pLocation;
        public IntPtr pDevMode;
        public string? pSepFile;
        public string? pPrintProcessor;
        public string? pDatatype;
        public string? pParameters;
        public IntPtr pSecurityDescriptor;
        public uint Attributes;
        public uint Priority;
        public uint DefaultPriority;
        public uint StartTime;
        public uint UntilTime;
        public uint Status;
        public uint cJobs;
        public uint AveragePPM;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME_NATIVE
    {
        public ushort wYear;
        public ushort wMonth;
        public ushort wDayOfWeek;
        public ushort wDay;
        public ushort wHour;
        public ushort wMinute;
        public ushort wSecond;
        public ushort wMilliseconds;
    }

    [DllImport(Dll, EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DllImport(Dll, EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint StartDocPrinter(IntPtr hPrinter, int level, [In] DOC_INFO_1 pDocInfo);

    [DllImport(Dll, EntryPoint = "StartPagePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartPagePrinter(IntPtr hPrinter);

    [DllImport(Dll, EntryPoint = "WritePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WritePrinter(IntPtr hPrinter, byte[] pBuf, int cbBuf, out int pcWritten);

    [DllImport(Dll, EntryPoint = "EndPagePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndPagePrinter(IntPtr hPrinter);

    [DllImport(Dll, EntryPoint = "EndDocPrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndDocPrinter(IntPtr hPrinter);

    [DllImport(Dll, EntryPoint = "ClosePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport(Dll, EntryPoint = "GetJobW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetJob(IntPtr hPrinter, uint jobId, int level, IntPtr pJob, int cbBuf, out int pcbNeeded);

    [DllImport(Dll, EntryPoint = "GetPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPrinter(IntPtr hPrinter, int level, IntPtr pPrinter, uint cbBuf, out uint pcbNeeded);

    [DllImport(Dll, EntryPoint = "SetJobW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetJob(IntPtr hPrinter, uint jobId, uint level, IntPtr pJob, uint command);

    [DllImport(Dll, EntryPoint = "EnumPrintersW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumPrinters(
        uint flags,
        string? name,
        uint level,
        IntPtr pPrinterEnum,
        uint cbBuf,
        out uint pcbNeeded,
        out uint pcReturned);

    [DllImport(Dll, EntryPoint = "ReadPrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadPrinter(IntPtr hPrinter, [Out] byte[] pBuf, int cbBuf, out int pNoBytesRead);
}
