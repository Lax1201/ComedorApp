using System.Globalization;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Printing;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed class TicketPreviewService
{
    private readonly ComedorDbContext _db;
    private readonly RelojComedor _reloj;
    private readonly ReporteService _reportes;
    private readonly TicketRenderer _renderer;
    private readonly PrintingOptions _opciones;

    public TicketPreviewService(
        ComedorDbContext db,
        RelojComedor reloj,
        ReporteService reportes,
        TicketRenderer renderer,
        PrintingOptions opciones)
    {
        _db = db;
        _reloj = reloj;
        _reportes = reportes;
        _renderer = renderer;
        _opciones = opciones;
    }

    public async Task<TicketPreviewDto?> ObtenerComandaAsync(Guid comandaId, CancellationToken ct)
    {
        var comanda = await _db.Comandas
            .AsNoTracking()
            .Include(c => c.Detalles)
            .SingleOrDefaultAsync(c => c.Id == comandaId, ct);

        if (comanda is null)
        {
            return null;
        }

        var modelo = TicketModeloBuilder.CrearComanda(comanda, _reloj, reimpresion: false);
        var texto = EscPosPreview.Decodificar(
                _renderer.TicketCocina(modelo),
                _opciones.CodePage.EncodingName)
            .TrimEnd();

        return new TicketPreviewDto(
            comanda.Id,
            $"Comanda {comanda.NumeroDiario:000} · {comanda.NombreCliente}",
            texto);
    }

    public async Task<TicketPreviewDto> ObtenerReporteAsync(string fechaOperativa, CancellationToken ct)
    {
        var reporte = await _reportes.ObtenerAsync(fechaOperativa, ct);
        var fecha = RelojComedor.ParsearFecha(fechaOperativa);
        var modelo = TicketModeloBuilder.CrearReporte(reporte, fecha);
        var texto = EscPosPreview.Decodificar(
                _renderer.TicketReporteDiario(modelo),
                _opciones.CodePage.EncodingName)
            .TrimEnd();

        return new TicketPreviewDto(
            null,
            $"Reporte diario · {fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            texto);
    }
}
