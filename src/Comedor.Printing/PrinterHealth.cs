namespace Comedor.Printing;

public enum PrinterHealthState
{
    Ok,
    Offline,
    SinPapel,
    TapaAbierta,
    Atasco,
    Error,
    NoDisponible,
    NoEncontrada,
}

/// <summary>
/// Salud de la impresora reportada por el transporte, con banderas crudas para diagnóstico.
/// </summary>
public sealed record PrinterHealth(PrinterHealthState Estado, string Detalle, uint RawFlags = 0)
{
    public bool EsNormal => Estado == PrinterHealthState.Ok;

    public string RawFlagsHex => $"0x{RawFlags:X8}";

    public static PrinterHealth Normal(string detalle = "Impresora disponible.")
    {
        return new PrinterHealth(PrinterHealthState.Ok, detalle);
    }
}

/// <summary>Impresora instalada en Windows, útil para encontrar el nombre exacto.</summary>
public sealed record ImpresoraInstalada(
    string Nombre,
    string Puerto,
    string Driver,
    string Estado,
    uint RawFlags);
