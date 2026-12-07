namespace Comedor.Printing;

/// <summary>
/// Configuración de impresión enlazada a la sección <c>Printing</c> de appsettings.json.
/// Todos los valores dependientes de la impresora son supuestos iniciales calibrables.
/// </summary>
public sealed class PrintingOptions
{
    public const string Seccion = "Printing";

    public string Transport { get; set; } = NombresTransporte.WindowsSpooler;

    public string PrinterName { get; set; } = "AON PR-200";

    public int Columns { get; set; } = 48;

    public CodePageOptions CodePage { get; set; } = new();

    public bool EnableCut { get; set; } = true;

    public string CutCommandHex { get; set; } = "1D 56 42 03";

    public int FeedLinesBeforeCut { get; set; } = 4;

    public int JobTimeoutSeconds { get; set; } = 30;

    public int HealthPollSeconds { get; set; } = 5;

    public string StoreName { get; set; } = "Nombre del comedor";

    public string DumpDirectory { get; set; } = @"C:\ProgramData\Comedor\print-dumps";

    public bool EnableTestEndpoints { get; set; }

    public PrintingOptions Clonar()
    {
        var copia = (PrintingOptions)MemberwiseClone();
        copia.CodePage = new CodePageOptions
        {
            EscTId = CodePage.EscTId,
            EncodingName = CodePage.EncodingName,
        };
        return copia;
    }

    public void Validar()
    {
        if (string.IsNullOrWhiteSpace(StoreName))
        {
            throw new InvalidOperationException("Printing:StoreName no puede estar vacío.");
        }

        if (Columns < 20 || Columns > 100)
        {
            throw new InvalidOperationException("Printing:Columns debe estar entre 20 y 100 columnas.");
        }

        if (JobTimeoutSeconds < 1 || JobTimeoutSeconds > 600)
        {
            throw new InvalidOperationException("Printing:JobTimeoutSeconds debe estar entre 1 y 600 segundos.");
        }

        if (HealthPollSeconds < 1 || HealthPollSeconds > 120)
        {
            throw new InvalidOperationException("Printing:HealthPollSeconds debe estar entre 1 y 120 segundos.");
        }

        if (FeedLinesBeforeCut < 0 || FeedLinesBeforeCut > 20)
        {
            throw new InvalidOperationException("Printing:FeedLinesBeforeCut debe estar entre 0 y 20.");
        }

        if (string.IsNullOrWhiteSpace(CodePage.EncodingName))
        {
            throw new InvalidOperationException("Printing:CodePage:EncodingName no puede estar vacío.");
        }

        if (CodePage.EscTId < 0 || CodePage.EscTId > 255)
        {
            throw new InvalidOperationException("Printing:CodePage:EscTId debe estar entre 0 y 255.");
        }

        _ = EscPosBuilder.ParsearHex(CutCommandHex, "Printing:CutCommandHex");
    }
}

public sealed class CodePageOptions
{
    public int EscTId { get; set; } = 19;

    public string EncodingName { get; set; } = "ibm858";
}

public static class NombresTransporte
{
    public const string WindowsSpooler = "WindowsSpooler";
    public const string File = "File";
    public const string Fake = "Fake";
}
