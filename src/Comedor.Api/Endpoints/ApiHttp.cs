using System.Text;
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

    public static async Task<(T? Valor, IResult? Error)> LeerJsonOpcionalAsync<T>(
        HttpRequest solicitud,
        CancellationToken ct)
    {
        if (solicitud.ContentLength == 0)
        {
            return (default, null);
        }

        string texto;
        using (var lector = new StreamReader(
            solicitud.Body,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true))
        {
            texto = await lector.ReadToEndAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(texto))
        {
            return (default, null);
        }

        if (!solicitud.HasJsonContentType())
        {
            return (default, Problema(
                400,
                "Solicitud inválida",
                "El cuerpo debe ser JSON válido con el esquema esperado y Content-Type application/json."));
        }

        try
        {
            var valor = JsonSerializer.Deserialize<T>(
                texto,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return (valor, null);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (default, Problema(
                400,
                "Solicitud inválida",
                "El cuerpo debe ser JSON válido con el esquema esperado y Content-Type application/json."));
        }
    }
}
