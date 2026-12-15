using Comedor.Api.DTOs;
using Comedor.Api.Services;

namespace Comedor.Api.Endpoints;

public static class CreditosEndpoints
{
    public static IEndpointRouteBuilder MapCreditosEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/creditos/clientes",
            async (
                bool? activos,
                bool? soloActivos,
                CreditosService servicio,
                CancellationToken ct) =>
            {
                var soloActivosEfectivo = activos ?? soloActivos ?? false;
                var clientes = await servicio.ListarClientesAsync(soloActivosEfectivo, ct);
                return Results.Ok(clientes);
            });

        app.MapGet(
            "/api/creditos/clientes/{id:int}",
            async (int id, CreditosService servicio, CancellationToken ct) =>
            {
                var detalle = await servicio.ObtenerClienteAsync(id, ct);
                return detalle is null
                    ? ApiHttp.Problema(404, "Cliente no encontrado", "No existe un cliente de crédito con ese identificador.")
                    : Results.Ok(detalle);
            });

        app.MapPost(
            "/api/creditos/clientes/{id:int}/abonos",
            async (int id, HttpRequest http, CreditosService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<CrearAbonoRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var claveCabecera = http.Headers["Idempotency-Key"].ToString();
                var resultado = await servicio.RegistrarAbonoAsync(id, solicitud, claveCabecera, ct);

                if (resultado.Respuesta is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo registrar el abono",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                if (resultado.Codigo == 201)
                {
                    return Results.Created($"/api/creditos/clientes/{id}", resultado.Respuesta);
                }

                return Results.Ok(resultado.Respuesta);
            });

        app.MapPost(
            "/api/creditos/clientes/{id:int}/imprimir",
            async (int id, CreditosService servicio, CancellationToken ct) =>
            {
                var resultado = await servicio.SolicitarComprobanteAsync(id, ct);
                if (resultado.Comprobante is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo encolar el comprobante",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                return Results.Accepted($"/api/creditos/clientes/{id}", resultado.Comprobante);
            });

        return app;
    }
}
