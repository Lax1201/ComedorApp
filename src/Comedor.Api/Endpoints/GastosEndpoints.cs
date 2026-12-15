using Comedor.Api.DTOs;
using Comedor.Api.Services;

namespace Comedor.Api.Endpoints;

public static class GastosEndpoints
{
    public static IEndpointRouteBuilder MapGastosEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/gastos",
            async (string? fecha, GastosService servicio, CancellationToken ct) =>
            {
                try
                {
                    var dia = await servicio.ObtenerDiaAsync(fecha, ct);
                    return Results.Ok(dia);
                }
                catch (FormatException ex)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", ex.Message);
                }
            });

        app.MapPost(
            "/api/gastos",
            async (HttpRequest http, GastosService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<CrearGastoRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var claveCabecera = http.Headers["Idempotency-Key"].ToString();
                var resultado = await servicio.RegistrarAsync(solicitud, claveCabecera, ct);
                if (resultado.Gasto is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo registrar el gasto",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                if (resultado.Codigo == 201)
                {
                    return Results.Created($"/api/gastos/{resultado.Gasto.Id}", resultado.Gasto);
                }

                return Results.Ok(resultado.Gasto);
            });

        return app;
    }
}
