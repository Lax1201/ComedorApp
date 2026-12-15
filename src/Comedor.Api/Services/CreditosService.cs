using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Comedor.Printing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed record ResultadoCreditoOperacion(
    int Codigo,
    AbonoCreditoRespuesta? Respuesta,
    string? Titulo,
    string? Detalle);

public sealed record ResultadoComprobanteCredito(
    int Codigo,
    ComprobanteCreditoRespuesta? Comprobante,
    string? Titulo,
    string? Detalle);

public sealed class CreditosService
{
    private readonly ComedorDbContext _db;
    private readonly RelojComedor _reloj;
    private readonly PrintQueueSignal _cola;
    private readonly ILogger<CreditosService> _log;

    public CreditosService(
        ComedorDbContext db,
        RelojComedor reloj,
        PrintQueueSignal cola,
        ILogger<CreditosService> log)
    {
        _db = db;
        _reloj = reloj;
        _cola = cola;
        _log = log;
    }

    public static async Task SincronizarEstadosCreditoAsync(
        ComedorDbContext db,
        int clienteCreditoId,
        CancellationToken ct)
    {
        var comandas = await db.Comandas
            .Where(c => c.ClienteCreditoId == clienteCreditoId)
            .OrderBy(c => c.FechaCreacion)
            .ThenBy(c => c.NumeroDiario)
            .ToListAsync(ct);

        var abonos = await db.AbonosCredito
            .AsNoTracking()
            .Where(a => a.ClienteCreditoId == clienteCreditoId && !a.Anulado)
            .OrderBy(a => a.FechaCreacion)
            .ThenBy(a => a.Id)
            .Select(a => new { a.MontoCentavos, a.FechaCreacion })
            .ToListAsync(ct);

        var abonoIndex = 0;
        long restoAbono = abonos.Count > 0 ? abonos[0].MontoCentavos : 0;
        DateTime? fechaUltimoAbono = null;

        foreach (var comanda in comandas)
        {
            long pendiente = comanda.TotalCentavos;
            while (pendiente > 0 && abonoIndex < abonos.Count)
            {
                var usar = Math.Min(pendiente, restoAbono);
                pendiente -= usar;
                restoAbono -= usar;
                fechaUltimoAbono = abonos[abonoIndex].FechaCreacion;
                if (restoAbono == 0)
                {
                    abonoIndex++;
                    if (abonoIndex < abonos.Count)
                    {
                        restoAbono = abonos[abonoIndex].MontoCentavos;
                    }
                }
            }

            if (pendiente == 0)
            {
                comanda.EstadoPago = EstadoPago.PAGADA;
                comanda.FechaPago = fechaUltimoAbono;
            }
            else
            {
                comanda.EstadoPago = EstadoPago.A_CREDITO;
                comanda.FechaPago = null;
            }
        }
    }

    public async Task<IReadOnlyList<ClienteCreditoDto>> ListarClientesAsync(bool soloActivos, CancellationToken ct)
    {
        var clientes = await _db.ClientesCredito
            .AsNoTracking()
            .Where(c => !soloActivos || c.Activo)
            .OrderBy(c => c.Nombre)
            .ToListAsync(ct);

        if (clientes.Count == 0)
        {
            return [];
        }

        var ids = clientes.Select(c => c.Id).ToArray();
        var comandas = await _db.Comandas
            .AsNoTracking()
            .Where(c => c.ClienteCreditoId != null && ids.Contains(c.ClienteCreditoId.Value))
            .Select(c => new
            {
                ClienteId = c.ClienteCreditoId!.Value,
                c.TotalCentavos,
                c.EstadoPago,
                c.FechaCreacion,
            })
            .ToListAsync(ct);

        var abonos = await _db.AbonosCredito
            .AsNoTracking()
            .Where(a => ids.Contains(a.ClienteCreditoId))
            .Select(a => new
            {
                a.ClienteCreditoId,
                a.MontoCentavos,
                a.Anulado,
                a.FechaCreacion,
                a.FechaAnulacion,
            })
            .ToListAsync(ct);

        return clientes
            .Select(cliente =>
            {
                var cargosCliente = comandas.Where(c => c.ClienteId == cliente.Id).ToList();
                var abonosCliente = abonos.Where(a => a.ClienteCreditoId == cliente.Id).ToList();
                var totalCargos = cargosCliente.Sum(c => c.TotalCentavos);
                var totalAbonos = abonosCliente.Where(a => !a.Anulado).Sum(a => a.MontoCentavos);
                var pendientes = cargosCliente.Count(c => c.EstadoPago == EstadoPago.A_CREDITO);
                var ultimaActividad = CalcularUltimaActividad(
                    cargosCliente.Select(c => c.FechaCreacion),
                    abonosCliente.Select(a => (a.FechaCreacion, a.FechaAnulacion)));
                return new ClienteCreditoDto(
                    cliente.Id,
                    cliente.Nombre,
                    cliente.Nota,
                    cliente.Activo,
                    cliente.FechaCreacion,
                    Math.Max(0, totalCargos - totalAbonos),
                    pendientes,
                    ultimaActividad);
            })
            .ToArray();
    }

    public async Task<ClienteCreditoDetalleDto?> ObtenerClienteAsync(int clienteId, CancellationToken ct)
    {
        var cliente = await _db.ClientesCredito
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
        {
            return null;
        }

        var comandas = await _db.Comandas
            .AsNoTracking()
            .Where(c => c.ClienteCreditoId == clienteId)
            .OrderBy(c => c.FechaCreacion)
            .ThenBy(c => c.NumeroDiario)
            .ToListAsync(ct);

        var abonos = await _db.AbonosCredito
            .AsNoTracking()
            .Where(a => a.ClienteCreditoId == clienteId)
            .OrderBy(a => a.FechaCreacion)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);

        var totalCargos = comandas.Sum(c => c.TotalCentavos);
        var totalAbonosVigentes = abonos.Where(a => !a.Anulado).Sum(a => a.MontoCentavos);
        var saldo = Math.Max(0, totalCargos - totalAbonosVigentes);
        var pendientes = comandas.Count(c => c.EstadoPago == EstadoPago.A_CREDITO);
        var ultimaActividad = CalcularUltimaActividad(
            comandas.Select(c => c.FechaCreacion),
            abonos.Select(a => (a.FechaCreacion, a.FechaAnulacion)));

        var clienteDto = new ClienteCreditoDto(
            cliente.Id,
            cliente.Nombre,
            cliente.Nota,
            cliente.Activo,
            cliente.FechaCreacion,
            saldo,
            pendientes,
            ultimaActividad);

        var comandasDto = comandas
            .Select(c => new ComandaCreditoDto(
                c.Id,
                c.FechaOperativa,
                c.NumeroDiario,
                c.TipoPedido.ToString(),
                c.EstadoPago.ToString(),
                c.TotalCentavos,
                c.FechaCreacion,
                c.FechaPago,
                c.CantidadPlatos))
            .ToArray();

        var abonosDto = abonos.Select(MapearAbono).ToArray();

        return new ClienteCreditoDetalleDto(
            clienteDto,
            totalCargos,
            totalAbonosVigentes,
            comandasDto,
            abonosDto);
    }

    public async Task<ResultadoCreditoOperacion> RegistrarAbonoAsync(
        int clienteId,
        CrearAbonoRequest? solicitud,
        string? claveCabecera,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return ErrorOperacion(400, "Solicitud inválida", "El cuerpo de la solicitud es obligatorio.");
        }

        var clave = (string.IsNullOrWhiteSpace(claveCabecera) ? solicitud.ClaveIdempotencia : claveCabecera)?.Trim();
        if (string.IsNullOrWhiteSpace(clave))
        {
            return ErrorOperacion(
                400,
                "Solicitud inválida",
                "Falta la clave de idempotencia. Envíela en la cabecera 'Idempotency-Key' o en el campo 'claveIdempotencia'.");
        }

        if (clave.Length > 100)
        {
            return ErrorOperacion(400, "Solicitud inválida", "La clave de idempotencia no puede superar 100 caracteres.");
        }

        if (solicitud.MontoCentavos <= 0)
        {
            return ErrorOperacion(400, "Monto inválido", "El monto del abono debe ser mayor que cero.");
        }

        var nota = string.IsNullOrWhiteSpace(solicitud.Nota) ? null : solicitud.Nota.Trim();
        if (nota is { Length: > 200 })
        {
            return ErrorOperacion(400, "Solicitud inválida", "La nota del abono no puede superar 200 caracteres.");
        }

        var huella = CalcularHuellaAbono(clienteId, solicitud.MontoCentavos, nota);

        await BloqueoComedor.Comandas.WaitAsync(ct);
        try
        {
            var existente = await _db.AbonosCredito
                .AsNoTracking()
                .SingleOrDefaultAsync(a => a.ClaveIdempotencia == clave, ct);
            if (existente is not null)
            {
                return await CompararAbonoExistenteAsync(existente, clienteId, huella, ct);
            }

            var cliente = await _db.ClientesCredito
                .AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == clienteId, ct);
            if (cliente is null)
            {
                return ErrorOperacion(404, "Cliente no encontrado", "No existe un cliente de crédito con ese identificador.");
            }

            var ahora = _reloj.AhoraUtc.UtcDateTime;
            var fechaOperativa = _reloj.FechaOperativaActual();
            AbonoCredito? creado = null;

            await using var transaccion = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                var saldo = await CalcularSaldoAsync(clienteId, ct);
                if (solicitud.MontoCentavos > saldo)
                {
                    return ErrorOperacion(
                        400,
                        "Monto inválido",
                        $"El abono no puede superar el saldo pendiente de C$ {(saldo / 100m):0.00}.");
                }

                var abono = new AbonoCredito
                {
                    ClienteCreditoId = clienteId,
                    MontoCentavos = solicitud.MontoCentavos,
                    Nota = nota,
                    FechaCreacion = ahora,
                    FechaOperativa = fechaOperativa,
                    ClaveIdempotencia = clave,
                    HuellaSolicitud = huella,
                    Anulado = false,
                };
                _db.AbonosCredito.Add(abono);
                await _db.SaveChangesAsync(ct);

                await SincronizarEstadosCreditoAsync(_db, clienteId, ct);
                await _db.SaveChangesAsync(ct);
                await transaccion.CommitAsync(ct);
                creado = abono;
            }
            catch (DbUpdateException ex) when (EsConflictoClaveIdempotencia(ex))
            {
                await transaccion.RollbackAsync(ct);
                _db.ChangeTracker.Clear();

                var otro = await _db.AbonosCredito
                    .AsNoTracking()
                    .SingleOrDefaultAsync(a => a.ClaveIdempotencia == clave, ct);
                if (otro is not null)
                {
                    return await CompararAbonoExistenteAsync(otro, clienteId, huella, ct);
                }

                throw;
            }

            _log.LogInformation(
                "Abono {AbonoId} registrado para el cliente de crédito {ClienteCreditoId} por {MontoCentavos} centavos.",
                creado!.Id,
                clienteId,
                creado.MontoCentavos);

            var detalle = await ObtenerClienteAsync(clienteId, ct);
            return new ResultadoCreditoOperacion(
                201,
                new AbonoCreditoRespuesta(MapearAbono(creado), detalle!, false),
                null,
                null);
        }
        finally
        {
            BloqueoComedor.Comandas.Release();
        }
    }

    public async Task<ResultadoCreditoOperacion> AnularAbonoAsync(
        Guid abonoId,
        string? motivo,
        CancellationToken ct)
    {
        var motivoLimpio = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (motivoLimpio is { Length: > 200 })
        {
            return ErrorOperacion(400, "Solicitud inválida", "El motivo de anulación no puede superar 200 caracteres.");
        }

        await BloqueoComedor.Comandas.WaitAsync(ct);
        try
        {
            var abono = await _db.AbonosCredito.SingleOrDefaultAsync(a => a.Id == abonoId, ct);
            if (abono is null)
            {
                return ErrorOperacion(404, "Abono no encontrado", "No existe un abono con ese identificador.");
            }

            if (abono.Anulado)
            {
                return ErrorOperacion(409, "Abono ya anulado", "El abono ya fue anulado anteriormente.");
            }

            var ahora = _reloj.AhoraUtc.UtcDateTime;
            await using var transaccion = await _db.Database.BeginTransactionAsync(ct);
            abono.Anulado = true;
            abono.FechaAnulacion = ahora;
            abono.MotivoAnulacion = motivoLimpio;
            await _db.SaveChangesAsync(ct);

            await SincronizarEstadosCreditoAsync(_db, abono.ClienteCreditoId, ct);
            await _db.SaveChangesAsync(ct);
            await transaccion.CommitAsync(ct);

            _log.LogInformation(
                "Abono {AbonoId} anulado para el cliente de crédito {ClienteCreditoId}.",
                abono.Id,
                abono.ClienteCreditoId);

            var detalle = await ObtenerClienteAsync(abono.ClienteCreditoId, ct);
            return new ResultadoCreditoOperacion(
                200,
                new AbonoCreditoRespuesta(MapearAbono(abono), detalle!, false),
                null,
                null);
        }
        finally
        {
            BloqueoComedor.Comandas.Release();
        }
    }

    public async Task<ResultadoComprobanteCredito> SolicitarComprobanteAsync(
        int clienteId,
        CancellationToken ct)
    {
        var existe = await _db.ClientesCredito.AnyAsync(c => c.Id == clienteId, ct);
        if (!existe)
        {
            return new ResultadoComprobanteCredito(
                404,
                null,
                "Cliente no encontrado",
                "No existe un cliente de crédito con ese identificador.");
        }

        var ultimoIntento = await _db.TrabajosImpresion
            .Where(t => t.TipoImpresion == TipoImpresion.COMPROBANTE_CREDITO
                        && t.ClienteCreditoId == clienteId)
            .MaxAsync(t => (int?)t.NumeroIntento, ct) ?? 0;

        var trabajo = new TrabajoImpresion
        {
            ComandaId = null,
            ClienteCreditoId = clienteId,
            NumeroIntento = ultimoIntento + 1,
            NumeroRonda = 1,
            TipoImpresion = TipoImpresion.COMPROBANTE_CREDITO,
            Estado = EstadoImpresion.PENDIENTE,
            FechaCreacion = _reloj.AhoraUtc.UtcDateTime,
        };
        _db.TrabajosImpresion.Add(trabajo);
        await _db.SaveChangesAsync(ct);
        _cola.Notificar();

        _log.LogInformation(
            "Comprobante de crédito manual encolado para el cliente {ClienteCreditoId}, trabajo {TrabajoId}.",
            clienteId,
            trabajo.Id);

        return new ResultadoComprobanteCredito(
            202,
            new ComprobanteCreditoRespuesta(trabajo.Id, trabajo.Estado.ToString(), clienteId),
            null,
            null);
    }

    public async Task<TicketCreditoModelo?> CrearComprobanteModeloAsync(
        int clienteId,
        DateTime fechaTrabajo,
        CancellationToken ct)
    {
        var cliente = await _db.ClientesCredito
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
        {
            return null;
        }

        var saldo = await CalcularSaldoAsync(clienteId, ct);
        var ultimoAbono = await _db.AbonosCredito
            .AsNoTracking()
            .Where(a => a.ClienteCreditoId == clienteId && !a.Anulado)
            .OrderByDescending(a => a.FechaCreacion)
            .ThenByDescending(a => a.Id)
            .FirstOrDefaultAsync(ct);

        return TicketModeloBuilder.CrearComprobanteCredito(
            cliente,
            saldo,
            ultimoAbono,
            _reloj,
            fechaTrabajo);
    }

    private async Task<ResultadoCreditoOperacion> CompararAbonoExistenteAsync(
        AbonoCredito existente,
        int clienteIdSolicitado,
        string huella,
        CancellationToken ct)
    {
        if (!string.Equals(existente.HuellaSolicitud, huella, StringComparison.Ordinal)
            || existente.ClienteCreditoId != clienteIdSolicitado)
        {
            return ErrorOperacion(
                409,
                "Conflicto de idempotencia",
                "La clave de idempotencia ya fue usada con datos distintos. No se registró otro abono.");
        }

        var detalle = await ObtenerClienteAsync(existente.ClienteCreditoId, ct);
        return new ResultadoCreditoOperacion(
            200,
            new AbonoCreditoRespuesta(MapearAbono(existente), detalle!, Reutilizada: true),
            null,
            null);
    }

    private async Task<long> CalcularSaldoAsync(int clienteId, CancellationToken ct)
    {
        var totalCargos = await _db.Comandas
            .AsNoTracking()
            .Where(c => c.ClienteCreditoId == clienteId)
            .SumAsync(c => (long?)c.TotalCentavos, ct) ?? 0;
        var totalAbonos = await _db.AbonosCredito
            .AsNoTracking()
            .Where(a => a.ClienteCreditoId == clienteId && !a.Anulado)
            .SumAsync(a => (long?)a.MontoCentavos, ct) ?? 0;
        return Math.Max(0, totalCargos - totalAbonos);
    }

    private static DateTime? CalcularUltimaActividad(
        IEnumerable<DateTime> fechasComandas,
        IEnumerable<(DateTime FechaCreacion, DateTime? FechaAnulacion)> abonos)
    {
        DateTime? ultima = null;

        void Considerar(DateTime? fecha)
        {
            if (fecha is not null && (ultima is null || fecha > ultima))
            {
                ultima = fecha;
            }
        }

        foreach (var fecha in fechasComandas)
        {
            Considerar(fecha);
        }

        foreach (var abono in abonos)
        {
            Considerar(abono.FechaCreacion);
            Considerar(abono.FechaAnulacion);
        }

        return ultima;
    }

    private static AbonoCreditoDto MapearAbono(AbonoCredito abono)
    {
        return new AbonoCreditoDto(
            abono.Id,
            abono.ClienteCreditoId,
            abono.MontoCentavos,
            abono.Nota,
            abono.FechaCreacion,
            abono.FechaOperativa,
            abono.Anulado,
            abono.FechaAnulacion,
            abono.MotivoAnulacion);
    }

    private static string CalcularHuellaAbono(int clienteId, long montoCentavos, string? nota)
    {
        var canonico = new
        {
            clienteId,
            montoCentavos,
            nota,
        };
        var json = JsonSerializer.Serialize(canonico);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static bool EsConflictoClaveIdempotencia(DbUpdateException ex)
    {
        return ex.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite
               && sqlite.Message.Contains("ClaveIdempotencia", StringComparison.OrdinalIgnoreCase);
    }

    private static ResultadoCreditoOperacion ErrorOperacion(int codigo, string titulo, string detalle) =>
        new(codigo, null, titulo, detalle);
}
