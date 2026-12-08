using System.Globalization;
using Comedor.Api.Configuracion;
using Comedor.Api.Entities;

namespace Comedor.Api.Services;

/// <summary>
/// Fecha operativa de Nicaragua (America/Managua, UTC-6 sin horario de verano) y
/// conversiones para los tickets. El corte operativo es configurable.
/// </summary>
public sealed class RelojComedor
{
    private readonly TimeProvider _reloj;
    private readonly TimeZoneInfo _zona;
    private readonly TimeOnly _horaCorte;

    public RelojComedor(TimeProvider reloj, ComedorOptions opciones)
    {
        _reloj = reloj;
        _horaCorte = opciones.ObtenerHoraCorte();
        _zona = ObtenerZonaManagua();
    }

    public DateTimeOffset AhoraUtc => _reloj.GetUtcNow();

    public DateTime AhoraLocal => TimeZoneInfo.ConvertTimeFromUtc(AhoraUtc.UtcDateTime, _zona);

    public string FechaOperativaActual() => ObtenerFechaOperativa(AhoraUtc);

    public string ObtenerFechaOperativa(DateTimeOffset instanteUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(instanteUtc.UtcDateTime, _zona);
        var fecha = DateOnly.FromDateTime(local);

        if (TimeOnly.FromDateTime(local) < _horaCorte)
        {
            fecha = fecha.AddDays(-1);
        }

        return FormatearFecha(fecha);
    }

    public DateTime ConvertirALocal(DateTime utc)
    {
        var normalizado = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
        return TimeZoneInfo.ConvertTimeFromUtc(normalizado, _zona);
    }

    public static string FormatearFecha(DateOnly fecha) =>
        fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly ParsearFecha(string fecha)
    {
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var resultado))
        {
            throw new FormatException("La fecha debe tener el formato yyyy-MM-dd.");
        }

        return resultado;
    }

    private static TimeZoneInfo ObtenerZonaManagua()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Managua");
        }
        catch (TimeZoneNotFoundException)
        {
        }
        catch (InvalidTimeZoneException)
        {
        }

        // Nicaragua no aplica horario de verano: UTC-6 fijo como respaldo.
        // No se usa "Central Standard Time" porque en Windows sí aplica horario de verano.
        return TimeZoneInfo.CreateCustomTimeZone(
            "America/Managua",
            TimeSpan.FromHours(-6),
            "America/Managua",
            "America/Managua");
    }
}
