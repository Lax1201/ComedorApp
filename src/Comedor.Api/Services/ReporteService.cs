using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed class ReporteService
{
    private readonly ComedorDbContext _db;
    private readonly RelojComedor _reloj;
    private readonly PrintQueueSignal _cola;
    private readonly ILogger<ReporteService> _log;

    public ReporteService(
        ComedorDbContext db,
        RelojComedor reloj,
        PrintQueueSignal cola,
        ILogger<ReporteService> log)
    {
        _db = db;
        _reloj = reloj;
        _cola = cola;
        _log = log;
    }

    public async Task<ReporteDiarioDto> ObtenerAsync(string fechaOperativa, CancellationToken ct)
    {
        _ = RelojComedor.ParsearFecha(fechaOperativa);

        var cantidadOrdenes = await _db.Comandas
            .CountAsync(c => c.FechaOperativa == fechaOperativa, ct);

        var totalCentavos = await _db.Comandas
            .Where(c => c.FechaOperativa == fechaOperativa)
            .SumAsync(c => (long?)c.TotalCentavos, ct) ?? 0;

        var detalles = await (
                from detalle in _db.DetalleComandas.AsNoTracking()
                join comanda in _db.Comandas.AsNoTracking() on detalle.ComandaId equals comanda.Id
                where comanda.FechaOperativa == fechaOperativa
                select new
                {
                    detalle.ProductoId,
                    detalle.NombreProducto,
                    detalle.PrecioUnitarioCentavos,
                    detalle.Cantidad,
                    detalle.SubtotalCentavos,
                })
            .ToListAsync(ct);

        var productos = detalles
            .GroupBy(d => new { d.ProductoId, d.NombreProducto, d.PrecioUnitarioCentavos })
            .Select(grupo => new LineaReporteDto(
                grupo.Key.ProductoId,
                grupo.Key.NombreProducto,
                grupo.Key.PrecioUnitarioCentavos,
                grupo.Sum(d => d.Cantidad),
                grupo.Sum(d => d.SubtotalCentavos)))
            .ToList();

        var cargosEmpaque = await _db.Comandas
            .AsNoTracking()
            .Where(c => c.FechaOperativa == fechaOperativa && c.CargoEmpaqueCentavos > 0)
            .Select(c => c.CargoEmpaqueCentavos)
            .ToListAsync(ct);

        if (cargosEmpaque.Count > 0)
        {
            const long cargoPorEmpaque = 500;
            var cantidadEmpaques = cargosEmpaque.Sum(cargo => (int)(cargo / cargoPorEmpaque));
            var subtotalEmpaques = cargosEmpaque.Sum();

            productos.Add(new LineaReporteDto(
                0,
                "Empaque para llevar",
                cargoPorEmpaque,
                cantidadEmpaques,
                subtotalEmpaques));
        }

        var productosOrdenados = productos
            .OrderBy(linea => linea.NombreProducto)
            .ThenBy(linea => linea.PrecioUnitarioCentavos)
            .ToArray();

        var totalCreditoGenerado = await _db.Comandas
            .AsNoTracking()
            .Where(c => c.FechaOperativa == fechaOperativa && c.ClienteCreditoId != null)
            .SumAsync(c => (long?)c.TotalCentavos, ct) ?? 0;

        var totalAbonosCredito = await _db.AbonosCredito
            .AsNoTracking()
            .Where(a => a.FechaOperativa == fechaOperativa && !a.Anulado)
            .SumAsync(a => (long?)a.MontoCentavos, ct) ?? 0;

        var gastos = await _db.GastosMiscelaneos
            .AsNoTracking()
            .Where(g => g.FechaOperativa == fechaOperativa && !g.Anulado)
            .OrderBy(g => g.FechaCreacion)
            .ThenBy(g => g.Id)
            .Select(g => new LineaGastoReporteDto(g.Concepto, g.MontoCentavos, g.FechaCreacion))
            .ToListAsync(ct);

        var totalGastos = gastos.Sum(g => g.MontoCentavos);

        return new ReporteDiarioDto(
            fechaOperativa,
            cantidadOrdenes,
            totalCentavos,
            productosOrdenados,
            totalCreditoGenerado,
            totalAbonosCredito,
            gastos,
            totalGastos,
            totalCentavos - totalGastos);
    }

    public async Task<ReporteImpresionRespuesta> SolicitarImpresionAsync(
        string fechaOperativa,
        CancellationToken ct)
    {
        _ = RelojComedor.ParsearFecha(fechaOperativa);

        var ultimoIntento = await _db.TrabajosImpresion
            .Where(t => t.TipoImpresion == TipoImpresion.REPORTE_DIARIO
                        && t.FechaReporte == fechaOperativa)
            .MaxAsync(t => (int?)t.NumeroIntento, ct) ?? 0;

        var trabajo = new TrabajoImpresion
        {
            ComandaId = null,
            NumeroIntento = ultimoIntento + 1,
            TipoImpresion = TipoImpresion.REPORTE_DIARIO,
            Estado = EstadoImpresion.PENDIENTE,
            FechaCreacion = _reloj.AhoraUtc.UtcDateTime,
            FechaReporte = fechaOperativa,
        };

        _db.TrabajosImpresion.Add(trabajo);
        await _db.SaveChangesAsync(ct);
        _cola.Notificar();

        _log.LogInformation(
            "Reporte diario {Fecha} encolado para impresión como trabajo {TrabajoId}, intento {Intento}.",
            fechaOperativa,
            trabajo.Id,
            trabajo.NumeroIntento);

        return new ReporteImpresionRespuesta(trabajo.Id, trabajo.Estado.ToString(), fechaOperativa);
    }
}
