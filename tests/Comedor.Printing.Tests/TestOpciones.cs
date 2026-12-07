using Comedor.Printing;

namespace Comedor.Printing.Tests;

internal static class TestOpciones
{
    public static PrintingOptions Crear(int columns = 48, string codificacion = "ibm858")
    {
        return new PrintingOptions
        {
            Transport = NombresTransporte.File,
            PrinterName = "AON PR-200",
            Columns = columns,
            CodePage = new CodePageOptions { EscTId = 19, EncodingName = codificacion },
            EnableCut = true,
            CutCommandHex = "1D 56 42 03",
            FeedLinesBeforeCut = 4,
            JobTimeoutSeconds = 1,
            HealthPollSeconds = 1,
            StoreName = "Comedor de prueba",
            EnableTestEndpoints = true,
        };
    }

    public static TransportJobStatus EnCola(bool error = false, bool offline = false, bool sinPapel = false, bool intervencion = false, bool atasco = false)
    {
        return new TransportJobStatus
        {
            Existe = true,
            Fase = TransportJobPhase.EnCola,
            Error = error,
            Offline = offline,
            SinPapel = sinPapel,
            IntervencionUsuario = intervencion,
            Atascado = atasco,
            RawFlags = 0x00000008,
        };
    }

    public static TransportJobStatus Imprimiendo(bool error = false, bool offline = false, bool sinPapel = false)
    {
        return new TransportJobStatus
        {
            Existe = true,
            Fase = TransportJobPhase.Imprimiendo,
            Error = error,
            Offline = offline,
            SinPapel = sinPapel,
            RawFlags = 0x00000010,
        };
    }

    public static TransportJobStatus Completo()
    {
        return new TransportJobStatus
        {
            Existe = true,
            Fase = TransportJobPhase.Completo,
            RawFlags = 0x00001080,
        };
    }
}
