using Comedor.Api.DTOs;
using Comedor.Api.Services;

namespace Comedor.Api.Endpoints;

public static class ComandasEndpoints
{
    public static IEndpointRouteBuilder MapComandasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(
            "/api/comandas",
            async (HttpRequest http, ComandaService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<CrearComandaRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var claveCabecera = http.Headers["Idempotency-Key"].ToString();
                var resultado = await servicio.CrearAsync(solicitud, claveCabecera, ct);

                if (resultado.Comanda is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo crear la comanda",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                if (resultado.Codigo == 201)
                {
                    return Results.Created($"/api/comandas/{resultado.Comanda.Id}", resultado.Comanda);
                }

                return Results.Ok(resultado.Comanda);
            });

        app.MapPost(
            "/api/comandas/{id:guid}/adiciones",
            async (Guid id, HttpRequest http, ComandaService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<CrearAdicionRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var claveCabecera = http.Headers["Idempotency-Key"].ToString();
                var resultado = await servicio.AgregarAdicionAsync(id, solicitud, claveCabecera, ct);

                if (resultado.Adicion is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo agregar la adición",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                if (resultado.Codigo == 201)
                {
                    return Results.Created($"/api/comandas/{id}", resultado.Adicion);
                }

                return Results.Ok(resultado.Adicion);
            });

        app.MapGet(
            "/api/comandas",
            async (
                string? fecha,
                string? estadoPago,
                string? q,
                int? pagina,
                ComandaService servicio,
                CancellationToken ct) =>
            {
                var resultado = await servicio.ListarAsync(fecha, estadoPago, q, pagina ?? 1, ct);
                if (resultado.Lista is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo listar las comandas",
                        resultado.Detalle ?? "Revise los filtros.");
                }

                return Results.Ok(resultado.Lista);
            });

        app.MapGet(
            "/api/comandas/{id:guid}",
            async (Guid id, ComandaService servicio, CancellationToken ct) =>
            {
                var comanda = await servicio.ObtenerDetalleAsync(id, ct);
                return comanda is null
                    ? ApiHttp.Problema(404, "Comanda no encontrada", "No existe una comanda con ese identificador.")
                    : Results.Ok(comanda);
            });

        app.MapGet(
            "/api/comandas/por-numero/{fecha}/{numero:int}",
            async (string fecha, int numero, ComandaService servicio, CancellationToken ct) =>
            {
                try
                {
                    _ = RelojComedor.ParsearFecha(fecha);
                }
                catch (FormatException ex)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", ex.Message);
                }

                if (numero < 1)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", "El número de comanda debe ser mayor que cero.");
                }

                var comanda = await servicio.ObtenerDetallePorNumeroAsync(fecha, numero, ct);
                return comanda is null
                    ? ApiHttp.Problema(
                        404,
                        "Comanda no encontrada",
                        $"No existe la comanda {numero} para la fecha {fecha}.")
                    : Results.Ok(comanda);
            });

        app.MapPut(
            "/api/comandas/{id:guid}/pago",
            async (Guid id, ComandaService servicio, CancellationToken ct) =>
            {
                var comanda = await servicio.MarcarPagadaAsync(id, ct);
                return comanda is null
                    ? ApiHttp.Problema(404, "Comanda no encontrada", "No existe una comanda con ese identificador.")
                    : Results.Ok(comanda);
            });

        app.MapPut(
            "/api/comandas/{id:guid}/credito",
            async (Guid id, HttpRequest http, ComandaService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<PasarCreditoRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var resultado = await servicio.PasarACreditoAsync(id, solicitud?.ClienteCreditoId, ct);
                if (resultado.Comanda is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo pasar la comanda a crédito",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                return Results.Ok(resultado.Comanda);
            });

        return app;
    }
}
