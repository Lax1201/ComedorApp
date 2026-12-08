using System.Security.Cryptography;
using Comedor.Api.Configuracion;
using Comedor.Api.Data;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed record ResultadoLoginAdmin(
    bool Exito,
    string? Token,
    DateTimeOffset? ExpiraEn,
    int Codigo,
    string? Titulo,
    string? Detalle);

public sealed class AdminAuthService
{
    private const int Iteraciones = 100_000;
    private const int LongitudHash = 32;
    private const int LongitudSal = 16;

    private readonly ComedorDbContext _db;
    private readonly AdminOptions _opciones;
    private readonly AdminSessionStore _sesiones;
    private readonly ILogger<AdminAuthService> _log;

    public AdminAuthService(
        ComedorDbContext db,
        AdminOptions opciones,
        AdminSessionStore sesiones,
        ILogger<AdminAuthService> log)
    {
        _db = db;
        _opciones = opciones;
        _sesiones = sesiones;
        _log = log;
    }

    public async Task InicializarAsync(CancellationToken ct)
    {
        var configuracion = await _db.ConfiguracionesAdministracion
            .SingleOrDefaultAsync(c => c.Id == 1, ct);

        if (configuracion is not null && !string.IsNullOrWhiteSpace(configuracion.PinHash))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_opciones.PinInicial))
        {
            _log.LogWarning(
                "No hay PIN administrativo configurado. La administración quedará deshabilitada. " +
                "Configure Admin:PinInicial en C:\\ProgramData\\Comedor\\config\\admin.json.");
            return;
        }

        if (!AdminOptions.EsPinValido(_opciones.PinInicial))
        {
            _log.LogError(
                "Admin:PinInicial no tiene un formato válido (4 a 12 dígitos). La administración quedará deshabilitada.");
            return;
        }

        var (hash, sal) = Hashear(_opciones.PinInicial);
        var nueva = new ConfiguracionAdministracion
        {
            Id = 1,
            PinHash = hash,
            PinSalt = sal,
            Iteraciones = Iteraciones,
            FechaActualizacion = DateTime.UtcNow,
        };

        if (configuracion is null)
        {
            _db.ConfiguracionesAdministracion.Add(nueva);
        }
        else
        {
            configuracion.PinHash = hash;
            configuracion.PinSalt = sal;
            configuracion.Iteraciones = Iteraciones;
            configuracion.FechaActualizacion = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        _log.LogInformation("PIN administrativo inicial configurado.");
    }

    public async Task<ResultadoLoginAdmin> LoginAsync(string? pin, string ip, CancellationToken ct)
    {
        if (!_sesiones.PuedeIntentar(ip, out var espera))
        {
            var minutos = Math.Max(1, (int)Math.Ceiling(espera.TotalMinutes));
            return new ResultadoLoginAdmin(
                false,
                null,
                null,
                429,
                "Demasiados intentos",
                $"Demasiados intentos de PIN. Espere {minutos} minuto(s) e intente de nuevo.");
        }

        if (string.IsNullOrWhiteSpace(pin) || !AdminOptions.EsPinValido(pin))
        {
            _sesiones.RegistrarFallo(ip);
            return new ResultadoLoginAdmin(
                false,
                null,
                null,
                401,
                "PIN incorrecto",
                "El PIN debe tener entre 4 y 12 dígitos.");
        }

        var configuracion = await _db.ConfiguracionesAdministracion
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == 1, ct);

        if (configuracion is null || string.IsNullOrWhiteSpace(configuracion.PinHash))
        {
            return new ResultadoLoginAdmin(
                false,
                null,
                null,
                503,
                "Administración no configurada",
                "No hay un PIN administrativo configurado. Configure Admin:PinInicial y reinicie la API.");
        }

        if (!Verificar(pin, configuracion))
        {
            _sesiones.RegistrarFallo(ip);
            _log.LogWarning("Intento de PIN administrativo fallido desde {Ip}.", ip);
            return new ResultadoLoginAdmin(
                false,
                null,
                null,
                401,
                "PIN incorrecto",
                "El PIN administrativo no es correcto.");
        }

        _sesiones.RegistrarExito(ip);
        var token = _sesiones.CrearSesion(out var expiraEn);
        return new ResultadoLoginAdmin(true, token, expiraEn, 200, null, null);
    }

    public static (string Hash, string Sal) Hashear(string pin)
    {
        var sal = RandomNumberGenerator.GetBytes(LongitudSal);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            pin,
            sal,
            Iteraciones,
            HashAlgorithmName.SHA256,
            LongitudHash);

        return (Convert.ToBase64String(hash), Convert.ToBase64String(sal));
    }

    public static bool Verificar(string pin, ConfiguracionAdministracion configuracion)
    {
        byte[] sal;
        byte[] hashGuardado;
        try
        {
            sal = Convert.FromBase64String(configuracion.PinSalt);
            hashGuardado = Convert.FromBase64String(configuracion.PinHash);
        }
        catch (FormatException)
        {
            return false;
        }

        var iteraciones = configuracion.Iteraciones > 0 ? configuracion.Iteraciones : Iteraciones;
        var hashCalculado = Rfc2898DeriveBytes.Pbkdf2(
            pin,
            sal,
            iteraciones,
            HashAlgorithmName.SHA256,
            hashGuardado.Length);

        return CryptographicOperations.FixedTimeEquals(hashCalculado, hashGuardado);
    }
}
