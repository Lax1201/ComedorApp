using System.Security.Cryptography;
using Comedor.Api.Configuracion;

namespace Comedor.Api.Services;

/// <summary>Tokens de sesión cortos y límite de intentos de PIN, en memoria.</summary>
public sealed class AdminSessionStore
{
    private sealed class Intentos
    {
        public int Fallos { get; set; }

        public DateTimeOffset BloqueadoHasta { get; set; }
    }

    private readonly AdminOptions _opciones;
    private readonly TimeProvider _reloj;
    private readonly object _candado = new();
    private readonly Dictionary<string, Intentos> _intentos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _sesiones = new(StringComparer.Ordinal);

    public AdminSessionStore(AdminOptions opciones, TimeProvider reloj)
    {
        _opciones = opciones;
        _reloj = reloj;
    }

    public bool PuedeIntentar(string ip, out TimeSpan espera)
    {
        lock (_candado)
        {
            var ahora = _reloj.GetUtcNow();
            if (_intentos.TryGetValue(ip, out var intentos) && intentos.BloqueadoHasta > ahora)
            {
                espera = intentos.BloqueadoHasta - ahora;
                return false;
            }

            espera = TimeSpan.Zero;
            return true;
        }
    }

    public void RegistrarFallo(string ip)
    {
        lock (_candado)
        {
            var ahora = _reloj.GetUtcNow();
            if (!_intentos.TryGetValue(ip, out var intentos))
            {
                intentos = new Intentos();
                _intentos[ip] = intentos;
            }

            if (intentos.BloqueadoHasta > ahora)
            {
                return;
            }

            intentos.Fallos++;
            if (intentos.Fallos >= _opciones.MaxIntentos)
            {
                intentos.Fallos = 0;
                intentos.BloqueadoHasta = ahora.AddMinutes(_opciones.BloqueoMinutos);
            }
        }
    }

    public void RegistrarExito(string ip)
    {
        lock (_candado)
        {
            _intentos.Remove(ip);
        }
    }

    public string CrearSesion(out DateTimeOffset expiraEn)
    {
        lock (_candado)
        {
            LimpiarSesiones(_reloj.GetUtcNow());
            var token = Base64Url(RandomNumberGenerator.GetBytes(32));
            expiraEn = _reloj.GetUtcNow().AddMinutes(_opciones.SesionMinutos);
            _sesiones[token] = expiraEn;
            return token;
        }
    }

    public bool ValidarSesion(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        lock (_candado)
        {
            var ahora = _reloj.GetUtcNow();
            LimpiarSesiones(ahora);
            return _sesiones.TryGetValue(token, out var expira) && expira > ahora;
        }
    }

    public void Revocar(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        lock (_candado)
        {
            _sesiones.Remove(token);
        }
    }

    private void LimpiarSesiones(DateTimeOffset ahora)
    {
        if (_sesiones.Count == 0)
        {
            return;
        }

        foreach (var token in _sesiones.Where(s => s.Value <= ahora).Select(s => s.Key).ToArray())
        {
            _sesiones.Remove(token);
        }
    }

    private static string Base64Url(byte[] datos)
    {
        return Convert.ToBase64String(datos)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
