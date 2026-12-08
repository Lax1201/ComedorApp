using System.Globalization;

namespace Comedor.Api.Configuracion;

public sealed class ComedorOptions
{
    public const string Seccion = "Comedor";

    public string DataDirectory { get; set; } = @"C:\ProgramData\Comedor";

    public string HoraCorteOperativo { get; set; } = "00:00";

    public string? ConfigDirectory { get; set; }

    public bool CargarConfiguracionRuntime { get; set; } = true;

    public bool SeedDemo { get; set; }

    public int PaginaComandas { get; set; } = 20;

    public void Validar()
    {
        if (string.IsNullOrWhiteSpace(DataDirectory))
        {
            throw new InvalidOperationException("Comedor:DataDirectory no puede estar vacío.");
        }

        if (!TimeOnly.TryParseExact(HoraCorteOperativo, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new InvalidOperationException("Comedor:HoraCorteOperativo debe tener el formato HH:mm.");
        }

        if (PaginaComandas < 1 || PaginaComandas > 100)
        {
            throw new InvalidOperationException("Comedor:PaginaComandas debe estar entre 1 y 100.");
        }
    }

    public TimeOnly ObtenerHoraCorte()
    {
        return TimeOnly.ParseExact(HoraCorteOperativo, "HH:mm", CultureInfo.InvariantCulture);
    }

    public string ObtenerDirectorioConfig()
    {
        return string.IsNullOrWhiteSpace(ConfigDirectory)
            ? Path.Combine(DataDirectory, "config")
            : ConfigDirectory;
    }
}
