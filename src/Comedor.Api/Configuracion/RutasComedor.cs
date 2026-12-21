namespace Comedor.Api.Configuracion;

/// <summary>Rutas de datos fuera de la carpeta de binarios, según la especificación.</summary>
public sealed class RutasComedor
{
    public RutasComedor(ComedorOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);

        DirectorioDatos = Path.GetFullPath(opciones.DataDirectory);
        RutaBaseDatos = Path.Combine(DirectorioDatos, "comedor.db");
        DirectorioRespaldos = Path.Combine(DirectorioDatos, "backups");
        DirectorioLogs = Path.Combine(DirectorioDatos, "logs");
        DirectorioCertificados = Path.Combine(DirectorioDatos, "certs");
        DirectorioConfig = Path.GetFullPath(
            string.IsNullOrWhiteSpace(opciones.ConfigDirectory)
                ? Path.Combine(DirectorioDatos, "config")
                : opciones.ConfigDirectory);
        DirectorioVolcados = Path.Combine(DirectorioDatos, "print-dumps");
        DirectorioImagenesProductos = Path.Combine(DirectorioDatos, "media", "productos");
    }

    public string DirectorioDatos { get; }

    public string RutaBaseDatos { get; }

    public string DirectorioRespaldos { get; }

    public string DirectorioLogs { get; }

    public string DirectorioCertificados { get; }

    public string DirectorioConfig { get; }

    public string DirectorioVolcados { get; }

    public string DirectorioImagenesProductos { get; }

    public void CrearDirectorios()
    {
        Directory.CreateDirectory(DirectorioDatos);
        Directory.CreateDirectory(DirectorioRespaldos);
        Directory.CreateDirectory(DirectorioLogs);
        Directory.CreateDirectory(DirectorioCertificados);
        Directory.CreateDirectory(DirectorioConfig);
        Directory.CreateDirectory(DirectorioVolcados);
        Directory.CreateDirectory(DirectorioImagenesProductos);
    }

    public string? ObtenerUltimoRespaldo()
    {
        if (!Directory.Exists(DirectorioRespaldos))
        {
            return null;
        }

        return Directory.GetFiles(DirectorioRespaldos, "comedor-*.db")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }
}
