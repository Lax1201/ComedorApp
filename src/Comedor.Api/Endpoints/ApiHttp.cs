using System.Text.Json;

namespace Comedor.Api.Endpoints;

internal static class ApiHttp
{
    public static IResult Problema(int codigo, string titulo, string detalle)
    {
        return Results.Problem(
            title: titulo,
            detail: detalle,
            statusCode: codigo);
    }

    public static async Task<(T? Valor, IResult? Error)> LeerJsonAsync<T>(
        HttpRequest solicitud,
        CancellationToken ct)
    {
        try
        {
            var valor = await solicitud.ReadFromJsonAsync<T>(cancellationToken: ct);
            return (valor, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or BadHttpRequestException)
        {
            return (default, Problema(
                400,
                "Solicitud inválida",
                "El cuerpo debe ser JSON válido con el esquema esperado y Content-Type application/json."));
        }
    }
}
