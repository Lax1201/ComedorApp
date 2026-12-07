namespace Comedor.Printing;

public enum TransportJobPhase
{
    EnCola,
    Imprimiendo,
    Impreso,
    Completo,
    Eliminado,
    Desconocida,
}

/// <summary>
/// Estado del trabajo según el transporte. Incluye banderas interpretadas y los
/// valores crudos para diagnóstico.
/// </summary>
public sealed record TransportJobStatus
{
    public bool Existe { get; init; }

    public TransportJobPhase Fase { get; init; } = TransportJobPhase.Desconocida;

    public bool Error { get; init; }

    public bool Offline { get; init; }

    public bool SinPapel { get; init; }

    public bool IntervencionUsuario { get; init; }

    public bool Atascado { get; init; }

    /// <summary>Banderas crudas del trabajo (JOB_STATUS_* en el spooler).</summary>
    public uint RawFlags { get; init; }

    /// <summary>Banderas crudas de la impresora (PRINTER_STATUS_*), si se pudieron leer.</summary>
    public uint RawFlagsImpresora { get; init; }

    public string RawFlagsHex => $"0x{RawFlags:X8}";

    public string RawFlagsImpresoraHex => $"0x{RawFlagsImpresora:X8}";

    public bool TieneBanderaDeProblema =>
        Error || Offline || SinPapel || IntervencionUsuario || Atascado;

    public bool EsTerminal => Fase is TransportJobPhase.Impreso or TransportJobPhase.Completo;

    public static TransportJobStatus Ausente { get; } = new()
    {
        Existe = false,
        Fase = TransportJobPhase.Desconocida,
    };
}
