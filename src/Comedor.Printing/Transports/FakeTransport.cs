namespace Comedor.Printing.Transports;

/// <summary>
/// Transporte en memoria para pruebas automáticas. Permite programar resultados,
/// estados de trabajo, salud y cancelaciones, o reemplazar el comportamiento con delegados.
/// </summary>
public sealed class FakeTransport : IPrinterTransport
{
    private readonly object _candado = new();
    private readonly Queue<TransportSubmitResult> _enviosProgramados = new();
    private readonly Queue<TransportJobStatus> _estadosProgramados = new();
    private readonly Queue<PrinterHealth> _saludesProgramadas = new();
    private readonly Queue<bool> _cancelacionesProgramadas = new();
    private readonly List<byte[]> _datosEnviados = new();
    private readonly List<string> _nombresDocumento = new();
    private readonly List<string> _idsConsultados = new();
    private int _contadorIds;
    private TransportJobStatus? _ultimoEstado;
    private PrinterHealth? _ultimaSalud;
    private bool? _ultimaCancelacion;

    public Func<int, TransportSubmitResult>? AlEnviar { get; set; }

    public Func<string, int, TransportJobStatus>? AlConsultarTrabajo { get; set; }

    public Func<int, PrinterHealth>? AlConsultarSalud { get; set; }

    public Func<string, int, bool>? AlCancelar { get; set; }

    public int EnviosRealizados { get; private set; }

    public int ConsultasTrabajo { get; private set; }

    public int ConsultasSalud { get; private set; }

    public int Cancelaciones { get; private set; }

    public IReadOnlyList<byte[]> DatosEnviados
    {
        get
        {
            lock (_candado)
            {
                return _datosEnviados.Select(d => d.ToArray()).ToArray();
            }
        }
    }

    public IReadOnlyList<string> NombresDocumento
    {
        get
        {
            lock (_candado)
            {
                return _nombresDocumento.ToArray();
            }
        }
    }

    public IReadOnlyList<string> IdsConsultados
    {
        get
        {
            lock (_candado)
            {
                return _idsConsultados.ToArray();
            }
        }
    }

    public bool? UltimaCancelacionAceptada { get; private set; }

    public FakeTransport ProgramarEnvio(params TransportSubmitResult[] resultados)
    {
        lock (_candado)
        {
            foreach (var resultado in resultados)
            {
                _enviosProgramados.Enqueue(resultado);
            }
        }

        return this;
    }

    public FakeTransport ProgramarEstadoTrabajo(params TransportJobStatus[] estados)
    {
        lock (_candado)
        {
            foreach (var estado in estados)
            {
                _estadosProgramados.Enqueue(estado);
            }
        }

        return this;
    }

    public FakeTransport ProgramarSalud(params PrinterHealth[] saludes)
    {
        lock (_candado)
        {
            foreach (var salud in saludes)
            {
                _saludesProgramadas.Enqueue(salud);
            }
        }

        return this;
    }

    public FakeTransport ProgramarCancelacion(params bool[] resultados)
    {
        lock (_candado)
        {
            foreach (var resultado in resultados)
            {
                _cancelacionesProgramadas.Enqueue(resultado);
            }
        }

        return this;
    }

    public Task<TransportSubmitResult> SubmitAsync(byte[] data, string docName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(data);
        ct.ThrowIfCancellationRequested();

        int numeroEnvio;
        TransportSubmitResult resultado;
        lock (_candado)
        {
            EnviosRealizados++;
            numeroEnvio = EnviosRealizados;
            _datosEnviados.Add(data.ToArray());
            _nombresDocumento.Add(docName);

            if (AlEnviar is not null)
            {
                resultado = AlEnviar(numeroEnvio);
            }
            else if (_enviosProgramados.Count > 0)
            {
                resultado = _enviosProgramados.Dequeue();
            }
            else
            {
                resultado = TransportSubmitResult.Exitoso(
                    $"fake-{++_contadorIds}",
                    "Envío simulado aceptado.");
            }
        }

        return Task.FromResult(resultado);
    }

    public Task<TransportJobStatus> GetJobStatusAsync(string transportJobId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        TransportJobStatus estado;
        int numeroConsulta;
        lock (_candado)
        {
            ConsultasTrabajo++;
            numeroConsulta = ConsultasTrabajo;
            _idsConsultados.Add(transportJobId);

            if (AlConsultarTrabajo is not null)
            {
                estado = AlConsultarTrabajo(transportJobId, numeroConsulta);
            }
            else if (_estadosProgramados.Count > 0)
            {
                estado = _estadosProgramados.Dequeue();
                _ultimoEstado = estado;
            }
            else
            {
                estado = _ultimoEstado ?? new TransportJobStatus
                {
                    Existe = true,
                    Fase = TransportJobPhase.Completo,
                    RawFlags = 0x00001080,
                };
            }
        }

        return Task.FromResult(estado);
    }

    public Task<bool> TryCancelJobAsync(string transportJobId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        bool resultado;
        int numeroCancelacion;
        lock (_candado)
        {
            Cancelaciones++;
            numeroCancelacion = Cancelaciones;

            if (AlCancelar is not null)
            {
                resultado = AlCancelar(transportJobId, numeroCancelacion);
            }
            else if (_cancelacionesProgramadas.Count > 0)
            {
                resultado = _cancelacionesProgramadas.Dequeue();
                _ultimaCancelacion = resultado;
            }
            else
            {
                resultado = _ultimaCancelacion ?? true;
            }

            UltimaCancelacionAceptada = resultado;
        }

        return Task.FromResult(resultado);
    }

    public Task<PrinterHealth> GetHealthAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        PrinterHealth salud;
        lock (_candado)
        {
            ConsultasSalud++;

            if (AlConsultarSalud is not null)
            {
                salud = AlConsultarSalud(ConsultasSalud);
            }
            else if (_saludesProgramadas.Count > 0)
            {
                salud = _saludesProgramadas.Dequeue();
                _ultimaSalud = salud;
            }
            else
            {
                salud = _ultimaSalud ?? PrinterHealth.Normal("Simulación: impresora normal.");
            }
        }

        return Task.FromResult(salud);
    }
}
