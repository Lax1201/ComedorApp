namespace Comedor.PrintSpike;

internal static class UltimoTrabajo
{
    private static string RutaArchivo =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Comedor",
            "PrintSpike",
            "ultimo-trabajo.txt");

    public static void Guardar(string idTransporte)
    {
        try
        {
            var ruta = RutaArchivo;
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            File.WriteAllText(ruta, idTransporte);
        }
        catch
        {
            // El registro del último trabajo es una comodidad para 'estado'; no debe romper la impresión.
        }
    }

    public static string? Leer()
    {
        try
        {
            var ruta = RutaArchivo;
            return File.Exists(ruta) ? File.ReadAllText(ruta).Trim() : null;
        }
        catch
        {
            return null;
        }
    }
}
