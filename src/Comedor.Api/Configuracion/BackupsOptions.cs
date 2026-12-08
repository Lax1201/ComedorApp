using System.Globalization;

namespace Comedor.Api.Configuracion;

public sealed class BackupsOptions
{
    public const string Seccion = "Backups";

    public string? Directorio { get; set; }

    public string? CopiaExtraDirectorio { get; set; }

    public bool Habilitado { get; set; } = true;

    public int Retencion { get; set; } = 14;

    public string Hora { get; set; } = "00:30";

    public bool EjecutarAlIniciar { get; set; } = true;

    public void Validar()
    {
        if (Retencion is < 1 or > 365)
        {
            throw new InvalidOperationException("Backups:Retencion debe estar entre 1 y 365.");
        }

        if (!TimeOnly.TryParseExact(Hora, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new InvalidOperationException("Backups:Hora debe tener el formato HH:mm.");
        }
    }

    public TimeOnly ObtenerHora()
    {
        return TimeOnly.ParseExact(Hora, "HH:mm", CultureInfo.InvariantCulture);
    }
}
