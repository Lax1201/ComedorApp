using System.Net.Http.Json;
using System.Text.Json;
using Comedor.Api.DTOs;

namespace Comedor.Api.Tests;

internal static class PruebasHttp
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<HttpResponseMessage> PostJsonAsync<T>(
        HttpClient cliente,
        string url,
        T cuerpo,
        string? claveIdempotencia = null)
    {
        var solicitud = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(cuerpo, options: Json),
        };

        if (!string.IsNullOrWhiteSpace(claveIdempotencia))
        {
            solicitud.Headers.Add("Idempotency-Key", claveIdempotencia);
        }

        return await cliente.SendAsync(solicitud);
    }

    public static async Task<T?> LeerAsync<T>(HttpResponseMessage respuesta)
    {
        if (!respuesta.IsSuccessStatusCode)
        {
            var texto = await respuesta.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"La respuesta {(int)respuesta.StatusCode} no es exitosa: {texto}");
        }

        return await respuesta.Content.ReadFromJsonAsync<T>(Json);
    }

    public static async Task<(HttpResponseMessage Respuesta, ComandaResumenDto? Comanda)> CrearComandaAsync(
        HttpClient cliente,
        int productoId,
        string clave,
        int cantidad = 1,
        string nombre = "Cliente de prueba",
        string tipo = "PARA_AQUI",
        string? observaciones = null,
        int? segundoProductoId = null,
        int segundaCantidad = 1,
        int cantidadPlatos = 1,
        int? clienteCreditoId = null)
    {
        var lineas = new List<object>
        {
            new { productoId, cantidad, observaciones },
        };

        if (segundoProductoId is not null)
        {
            lineas.Add(new { productoId = segundoProductoId.Value, cantidad = segundaCantidad, observaciones = (string?)null });
        }

        var respuesta = await PostJsonAsync(
            cliente,
            "/api/comandas",
            new
            {
                tipoPedido = tipo,
                nombreCliente = nombre,
                observacionesGenerales = (string?)null,
                lineas,
                cantidadPlatos,
                clienteCreditoId,
            },
            clave);

        ComandaResumenDto? comanda = null;
        if (respuesta.IsSuccessStatusCode)
        {
            comanda = await respuesta.Content.ReadFromJsonAsync<ComandaResumenDto>(Json);
        }

        return (respuesta, comanda);
    }

    public static async Task<(HttpResponseMessage Respuesta, AdicionComandaDto? Adicion)> CrearAdicionAsync(
        HttpClient cliente,
        Guid comandaId,
        string clave,
        int productoId,
        int cantidad = 1,
        string? observaciones = null,
        int? segundoProductoId = null,
        int segundaCantidad = 1)
    {
        var lineas = new List<object>
        {
            new { productoId, cantidad, observaciones },
        };

        if (segundoProductoId is not null)
        {
            lineas.Add(new
            {
                productoId = segundoProductoId.Value,
                cantidad = segundaCantidad,
                observaciones = (string?)null,
            });
        }

        var respuesta = await PostJsonAsync(
            cliente,
            $"/api/comandas/{comandaId}/adiciones",
            new
            {
                claveIdempotencia = clave,
                lineas,
            },
            clave);

        AdicionComandaDto? adicion = null;
        if (respuesta.IsSuccessStatusCode)
        {
            adicion = await respuesta.Content.ReadFromJsonAsync<AdicionComandaDto>(Json);
        }

        return (respuesta, adicion);
    }

    public static async Task<string> LoginAdminAsync(HttpClient cliente, string pin = "2468")
    {
        var respuesta = await cliente.PostAsJsonAsync(
            "/api/admin/login",
            new { pin },
            Json);
        respuesta.EnsureSuccessStatusCode();
        var login = await respuesta.Content.ReadFromJsonAsync<LoginAdminRespuesta>(Json);
        return login?.Token ?? throw new InvalidOperationException("El login administrativo no devolvió token.");
    }

    public static HttpRequestMessage ConToken(
        HttpMethod metodo,
        string url,
        string token,
        object? cuerpo = null)
    {
        var solicitud = new HttpRequestMessage(metodo, url);
        solicitud.Headers.Add("X-Comedor-Token", token);
        if (cuerpo is not null)
        {
            solicitud.Content = JsonContent.Create(cuerpo, options: Json);
        }

        return solicitud;
    }

    public static async Task<ComandaDetalleDto> EsperarDetalleAsync(
        HttpClient cliente,
        Guid comandaId,
        Func<ComandaDetalleDto, bool> condicion,
        int maximoMilisegundos = 10000)
    {
        var inicio = Environment.TickCount64;
        while (Environment.TickCount64 - inicio < maximoMilisegundos)
        {
            var detalle = await cliente.GetFromJsonAsync<ComandaDetalleDto>(
                $"/api/comandas/{comandaId}",
                Json);

            if (detalle is not null && condicion(detalle))
            {
                return detalle;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"La comanda {comandaId} no alcanzó la condición esperada a tiempo.");
    }

    public static async Task<ComandaDetalleDto> EsperarEstadoImpresionAsync(
        HttpClient cliente,
        Guid comandaId,
        params string[] estados)
    {
        return await EsperarDetalleAsync(
            cliente,
            comandaId,
            detalle => estados.Contains(detalle.Resumen.EstadoImpresion, StringComparer.Ordinal));
    }
}
