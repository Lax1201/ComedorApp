using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed record ResultadoGastoOperacion(
    int Codigo,
    GastoDto? Gasto,
    string? Titulo,
    string? Detalle);

public sealed class GastosService
{
    private readonly ComedorDbContext _db;
    private readonly RelojComedor _reloj;
    private readonly ILogger<GastosService> _log;

    public GastosService(
        ComedorDbContext db,
        RelojComedor reloj,
        ILogger<GastosService> log)
    {
        _db = db;
        _reloj = reloj;
        _log = log;
    }

    public async Task<GastosDiaDto> ObtenerDiaAsync(string? fecha, CancellationToken ct)
    {
        var fechaOperativa = string.IsNullOrWhiteSpace(fecha)
            ? _reloj.FechaOperativaActual()
            : fecha.Trim();
        _ = RelojComedor.ParsearFecha(fechaOperativa);

        var gastos = await _db.GastosMiscelaneos
            .AsNoTracking()
            .Where(g => g.FechaOperativa == fechaOperativa)
            .OrderByDescending(g => g.FechaCreacion)
            .ThenByDescending(g => g.Id)
            .ToListAsync(ct);

        var totalGastos = gastos
            .Where(g => !g.Anulado)
            .Sum(g => g.MontoCentavos);

        var conceptosRecientes = await _db.GastosMiscelaneos
            .AsNoTracking()
            .Where(g => !g.Anulado)
            .OrderByDescending(g => g.FechaCreacion)
            .Select(g => g.Concepto)
            .ToListAsync(ct);

        var conceptosFrecuentes = conceptosRecientes
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToArray();

        return new GastosDiaDto(
            fechaOperativa,
            totalGastos,
            gastos.Select(MapearGasto).ToArray(),
            conceptosFrecuentes);
    }

    public async Task<ResultadoGastoOperacion> RegistrarAsync(
        CrearGastoRequest? solicitud,
        string? claveCabecera,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return ErrorGasto(400, "Solicitud inválida", "El cuerpo de la solicitud es obligatorio.");
        }

        var clave = (string.IsNullOrWhiteSpace(claveCabecera) ? solicitud.ClaveIdempotencia : claveCabecera)?.Trim();
        if (string.IsNullOrWhiteSpace(clave))
        {
            return ErrorGasto(
                400,
                "Solicitud inválida",
                "Falta la clave de idempotencia. Envíela en la cabecera 'Idempotency-Key' o en el campo 'claveIdempotencia'.");
        }

        if (clave.Length > 100)
        {
            return ErrorGasto(400, "Solicitud inválida", "La clave de idempotencia no puede superar 100 caracteres.");
        }

        var concepto = (solicitud.Concepto ?? string.Empty).Trim();
        if (concepto.Length is < 1 or > 150 || concepto.Any(char.IsControl))
        {
            return ErrorGasto(
                400,
                "Solicitud inválida",
                "El concepto del gasto es obligatorio y debe tener entre 1 y 150 caracteres.");
        }

        if (solicitud.MontoCentavos <= 0)
        {
            return ErrorGasto(400, "Monto inválido", "El monto del gasto debe ser mayor que cero.");
        }

        var huella = CalcularHuella(concepto, solicitud.MontoCentavos);

        await BloqueoComedor.Comandas.WaitAsync(ct);
        try
        {
            var existente = await _db.GastosMiscelaneos
                .AsNoTracking()
                .SingleOrDefaultAsync(g => g.ClaveIdempotencia == clave, ct);
            if (existente is not null)
            {
                return CompararExistente(existente, huella);
            }

            var gasto = new GastoMiscelaneo
            {
                FechaOperativa = _reloj.FechaOperativaActual(),
                FechaCreacion = _reloj.AhoraUtc.UtcDateTime,
                Concepto = concepto,
                MontoCentavos = solicitud.MontoCentavos,
                ClaveIdempotencia = clave,
                HuellaSolicitud = huella,
                Anulado = false,
            };
            _db.GastosMiscelaneos.Add(gasto);

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (EsConflictoClaveIdempotencia(ex))
            {
                _db.ChangeTracker.Clear();
                var otro = await _db.GastosMiscelaneos
                    .AsNoTracking()
                    .SingleOrDefaultAsync(g => g.ClaveIdempotencia == clave, ct);
                if (otro is not null)
                {
                    return CompararExistente(otro, huella);
                }

                throw;
            }

            _log.LogInformation(
                "Gasto misceláneo {GastoId} registrado en {FechaOperativa}: {Concepto} por {MontoCentavos} centavos.",
                gasto.Id,
                gasto.FechaOperativa,
                gasto.Concepto,
                gasto.MontoCentavos);

            return new ResultadoGastoOperacion(201, MapearGasto(gasto), null, null);
        }
        finally
        {
            BloqueoComedor.Comandas.Release();
        }
    }

    public async Task<ResultadoGastoOperacion> AnularAsync(
        Guid gastoId,
        string? motivo,
        CancellationToken ct)
    {
        var motivoLimpio = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (motivoLimpio is { Length: > 200 })
        {
            return ErrorGasto(400, "Solicitud inválida", "El motivo de anulación no puede superar 200 caracteres.");
        }

        await BloqueoComedor.Comandas.WaitAsync(ct);
        try
        {
            var gasto = await _db.GastosMiscelaneos.SingleOrDefaultAsync(g => g.Id == gastoId, ct);
            if (gasto is null)
            {
                return ErrorGasto(404, "Gasto no encontrado", "No existe un gasto con ese identificador.");
            }

            if (gasto.Anulado)
            {
                return new ResultadoGastoOperacion(200, MapearGasto(gasto), null, null);
            }

            gasto.Anulado = true;
            gasto.FechaAnulacion = _reloj.AhoraUtc.UtcDateTime;
            gasto.MotivoAnulacion = motivoLimpio;
            await _db.SaveChangesAsync(ct);

            _log.LogInformation(
                "Gasto misceláneo {GastoId} anulado con motivo: {Motivo}.",
                gasto.Id,
                motivoLimpio ?? "(sin motivo)");

            return new ResultadoGastoOperacion(200, MapearGasto(gasto), null, null);
        }
        finally
        {
            BloqueoComedor.Comandas.Release();
        }
    }

    private static ResultadoGastoOperacion CompararExistente(GastoMiscelaneo existente, string huella)
    {
        if (!string.Equals(existente.HuellaSolicitud, huella, StringComparison.Ordinal))
        {
            return ErrorGasto(
                409,
                "Conflicto de idempotencia",
                "La clave de idempotencia ya fue usada con un gasto distinto. No se registró otro gasto.");
        }

        return new ResultadoGastoOperacion(200, MapearGasto(existente), null, null);
    }

    public static GastoDto MapearGasto(GastoMiscelaneo gasto)
    {
        return new GastoDto(
            gasto.Id,
            gasto.FechaOperativa,
            gasto.FechaCreacion,
            gasto.Concepto,
            gasto.MontoCentavos,
            gasto.Anulado,
            gasto.FechaAnulacion,
            gasto.MotivoAnulacion);
    }

    private static string CalcularHuella(string concepto, long montoCentavos)
    {
        var canonico = new { concepto, montoCentavos };
        var json = JsonSerializer.Serialize(canonico);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static bool EsConflictoClaveIdempotencia(DbUpdateException ex)
    {
        return ex.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite
               && sqlite.Message.Contains("ClaveIdempotencia", StringComparison.OrdinalIgnoreCase);
    }

    private static ResultadoGastoOperacion ErrorGasto(int codigo, string titulo, string detalle) =>
        new(codigo, null, titulo, detalle);
}
