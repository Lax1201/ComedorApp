using System.ComponentModel;
using System.Runtime.Versioning;
using System.Text.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Comedor.Api.Services;
using Comedor.Printing;
using Comedor.Printing.Transports;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Endpoints;

public static class ImpresionEndpoints
{
    public static IEndpointRouteBuilder MapImpresionEndpoints(
        this IEndpointRouteBuilder app,
        bool habilitarPruebas)
    {
        app.MapGet(
            "/api/impresion/estado",
            async (
                IPrinterTransport transporte,
                PrintingOptions opciones,
                PrintTestService servicio,
                ComedorDbContext db,
                CancellationToken ct) =>
            {
                PrinterHealth salud;
                try
                {
                    salud = await transporte.GetHealthAsync(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    salud = new PrinterHealth(
                        PrinterHealthState.NoDisponible,
                        $"No se pudo consultar la impresora: {ex.Message}");
                }

                var pendientes = await db.TrabajosImpresion
                    .CountAsync(t => t.Estado == EstadoImpresion.PENDIENTE, ct);
                var enProceso = await db.TrabajosImpresion
                    .CountAsync(t => t.Estado == EstadoImpresion.EN_PROCESO, ct);
                var enviados = await db.TrabajosImpresion
                    .CountAsync(t => t.Estado == EstadoImpresion.ENVIADO, ct);

                var ultimo = await db.TrabajosImpresion
                    .AsNoTracking()
                    .OrderByDescending(t => t.FechaCreacion)
                    .ThenByDescending(t => t.NumeroIntento)
                    .FirstOrDefaultAsync(ct);

                return Results.Ok(new EstadoImpresionRespuesta(
                    opciones.Transport,
                    opciones.PrinterName,
                    opciones.Columns,
                    new CodePageRespuesta(opciones.CodePage.EscTId, opciones.CodePage.EncodingName),
                    new SaludRespuesta(salud.Estado.ToString(), salud.Detalle, salud.RawFlagsHex),
                    pendientes,
                    enProceso,
                    enviados,
                    servicio.ContarPruebasEnCurso(),
                    habilitarPruebas,
                    ultimo is null ? null : ComandaService.MapearTrabajo(ultimo)));
            });

        app.MapGet(
            "/api/impresion/comanda/{id:guid}",
            async (Guid id, ComedorDbContext db, CancellationToken ct) =>
            {
                var comanda = await db.Comandas
                    .AsNoTracking()
                    .Include(c => c.TrabajosImpresion)
                    .SingleOrDefaultAsync(c => c.Id == id, ct);

                if (comanda is null)
                {
                    return ApiHttp.Problema(
                        404,
                        "Comanda no encontrada",
                        "No existe una comanda con ese identificador.");
                }

                var trabajos = comanda.TrabajosImpresion
                    .OrderByDescending(t => t.FechaCreacion)
                    .ThenByDescending(t => t.NumeroIntento)
                    .Select(ComandaService.MapearTrabajo)
                    .ToArray();

                return Results.Ok(new ImpresionComandaRespuesta(id, trabajos));
            });

        app.MapPost(
            "/api/impresion/comanda/{id:guid}/reimprimir",
            async (Guid id, ComandaService servicio, CancellationToken ct) =>
            {
                var respuesta = await servicio.CrearReimpresionAsync(id, ct);
                if (respuesta is null)
                {
                    return ApiHttp.Problema(
                        404,
                        "Comanda no encontrada",
                        "No existe una comanda con ese identificador.");
                }

                return Results.Accepted($"/api/impresion/comanda/{id}", respuesta);
            });

        app.MapGet(
            "/api/impresion/comanda/{id:guid}/vista-previa",
            async (Guid id, TicketPreviewService servicio, CancellationToken ct) =>
            {
                var vista = await servicio.ObtenerComandaAsync(id, ct);
                return vista is null
                    ? ApiHttp.Problema(
                        404,
                        "Comanda no encontrada",
                        "No existe una comanda con ese identificador.")
                    : Results.Ok(vista);
            });

        app.MapGet(
            "/api/impresion/reporte/{fecha}/vista-previa",
            async (string fecha, TicketPreviewService servicio, CancellationToken ct) =>
            {
                try
                {
                    var vista = await servicio.ObtenerReporteAsync(fecha, ct);
                    return Results.Ok(vista);
                }
                catch (FormatException ex)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", ex.Message);
                }
            });

        if (!habilitarPruebas)
        {
            return app;
        }

        app.MapGet(
            "/api/impresion/impresoras",
            async (IPrinterTransport transporte, CancellationToken ct) =>
            {
                if (!OperatingSystem.IsWindows())
                {
                    return Results.Problem(
                        title: "Listado no disponible",
                        detail: "El listado de impresoras solo está disponible cuando la API se ejecuta en Windows.",
                        statusCode: 400);
                }

                if (transporte is not WindowsSpoolerTransport spooler)
                {
                    return Results.Problem(
                        title: "Listado no disponible",
                        detail: "El listado de impresoras requiere Printing:Transport = \"WindowsSpooler\".",
                        statusCode: 400);
                }

                try
                {
                    var impresoras = await ListarImpresorasAsync(spooler, ct);

                    return Results.Ok(impresoras.Select(i => new ImpresoraRespuesta(
                        i.Nombre,
                        i.Puerto,
                        i.Driver,
                        i.Estado,
                        $"0x{i.RawFlags:X8}")));
                }
                catch (TimeoutException)
                {
                    return Results.Problem(
                        title: "El spooler no respondió",
                        detail: "Windows no respondió al listado de impresoras en 10 segundos.",
                        statusCode: 503);
                }
                catch (Win32Exception ex)
                {
                    return Results.Problem(
                        title: "No se pudo listar las impresoras",
                        detail: ex.Message,
                        statusCode: 500);
                }
            });

        app.MapPost(
            "/api/impresion/prueba",
            async (HttpRequest solicitudHttp, PrintTestService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<PruebaImpresionSolicitud>(solicitudHttp, ct);
                if (error is not null)
                {
                    return error;
                }

                if (solicitud is null || string.IsNullOrWhiteSpace(solicitud.Tipo))
                {
                    return ApiHttp.Problema(
                        400,
                        "Solicitud inválida",
                        $"Falta el campo 'tipo'. Tipos válidos: {string.Join(", ", TiposPruebaImpresion.Validos)}.");
                }

                var tipo = solicitud.Tipo;
                if (!TiposPruebaImpresion.Validos.Contains(tipo, StringComparer.Ordinal))
                {
                    return ApiHttp.Problema(
                        400,
                        "Solicitud inválida",
                        $"El tipo '{tipo}' no es válido. Use exactamente uno de: {string.Join(", ", TiposPruebaImpresion.Validos)}.");
                }

                var resultado = await servicio.EnviarPruebaAsync(tipo, ct);
                if (!resultado.Exito)
                {
                    var detalle = resultado.MensajeError ?? "El transporte no pudo enviar la prueba.";
                    if (!string.IsNullOrWhiteSpace(resultado.IdTransporte))
                    {
                        detalle += $" El spooler creó el trabajo {resultado.IdTransporte}; " +
                                   "no reenvíe automáticamente y revise la cola de impresión.";
                    }

                    return Results.Problem(
                        title: "No se pudo enviar la prueba a la impresora",
                        detail: detalle,
                        statusCode: 502);
                }

                var prueba = resultado.Prueba!;
                return Results.Accepted(
                    $"/api/impresion/prueba/{prueba.IdPrueba}",
                    new PruebaEnviadaRespuesta(prueba.IdPrueba, prueba.IdTransporte, prueba.Estado));
            });

        app.MapGet(
            "/api/impresion/prueba/{idPrueba:guid}",
            (Guid idPrueba, PrintTestService servicio) =>
            {
                var prueba = servicio.Obtener(idPrueba);
                if (prueba is null)
                {
                    return Results.Problem(
                        title: "Prueba no encontrada",
                        detail: "La prueba no existe o fue descartada de la memoria (solo se conservan las últimas 50).",
                        statusCode: 404);
                }

                return Results.Ok(prueba);
            });

        return app;
    }

    [SupportedOSPlatform("windows")]
    private static async Task<IReadOnlyList<ImpresoraInstalada>> ListarImpresorasAsync(
        WindowsSpoolerTransport spooler,
        CancellationToken ct)
    {
        var tarea = Task.Run(() => spooler.ListarImpresoras(), CancellationToken.None);
        return await tarea.WaitAsync(TimeSpan.FromSeconds(10), ct);
    }
}
