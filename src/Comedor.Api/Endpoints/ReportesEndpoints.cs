using Comedor.Api.Services;

namespace Comedor.Api.Endpoints;

public static class ReportesEndpoints
{
    public static IEndpointRouteBuilder MapReportesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/reportes/ventas-diarias",
            async (
                string? fecha,
                ReporteService servicio,
                RelojComedor reloj,
                CancellationToken ct) =>
            {
                var fechaOperativa = string.IsNullOrWhiteSpace(fecha)
                    ? reloj.FechaOperativaActual()
                    : fecha;

                try
                {
                    _ = RelojComedor.ParsearFecha(fechaOperativa);
                }
                catch (FormatException ex)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", ex.Message);
                }

                var reporte = await servicio.ObtenerAsync(fechaOperativa, ct);
                return Results.Ok(reporte);
            });

        app.MapPost(
            "/api/reportes/ventas-diarias/imprimir",
            async (
                string? fecha,
                ReporteService servicio,
                RelojComedor reloj,
                CancellationToken ct) =>
            {
                var fechaOperativa = string.IsNullOrWhiteSpace(fecha)
                    ? reloj.FechaOperativaActual()
                    : fecha;

                try
                {
                    _ = RelojComedor.ParsearFecha(fechaOperativa);
                }
                catch (FormatException ex)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", ex.Message);
                }

                var respuesta = await servicio.SolicitarImpresionAsync(fechaOperativa, ct);
                return Results.Json(respuesta, statusCode: StatusCodes.Status202Accepted);
            });

        return app;
    }
}
