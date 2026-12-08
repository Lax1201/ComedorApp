using Comedor.Api.Services;
using Microsoft.Extensions.Primitives;

namespace Comedor.Api.Middleware;

/// <summary>
/// Protege /api/admin/* (excepto login) y, cuando están habilitados, los endpoints
/// de prueba de impresión de la Fase 1. El token viaja en X-Comedor-Token o Bearer.
/// </summary>
public sealed class AdminAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly AdminSessionStore _sesiones;
    private readonly IConfiguration _configuracion;

    public AdminAuthMiddleware(
        RequestDelegate next,
        AdminSessionStore sesiones,
        IConfiguration configuracion)
    {
        _next = next;
        _sesiones = sesiones;
        _configuracion = configuracion;
    }

    public async Task InvokeAsync(HttpContext contexto)
    {
        var ruta = contexto.Request.Path;
        var esLogin = ruta.StartsWithSegments("/api/admin/login");
        var esAdmin = ruta.StartsWithSegments("/api/admin") && !esLogin;

        var pruebasHabilitadas = _configuracion.GetValue<bool>("Printing:EnableTestEndpoints");
        var esPrueba = pruebasHabilitadas
                       && (ruta.StartsWithSegments("/api/impresion/prueba")
                           || ruta.StartsWithSegments("/api/impresion/impresoras"));

        if (!esAdmin && !esPrueba)
        {
            await _next(contexto);
            return;
        }

        var token = ObtenerToken(contexto);
        if (!_sesiones.ValidarSesion(token))
        {
            await Results.Problem(
                    title: "No autorizado",
                    detail: "Inicie sesión en la administración y envíe el token en X-Comedor-Token.",
                    statusCode: StatusCodes.Status401Unauthorized)
                .ExecuteAsync(contexto);
            return;
        }

        await _next(contexto);
    }

    private static string? ObtenerToken(HttpContext contexto)
    {
        var encabezado = contexto.Request.Headers["X-Comedor-Token"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(encabezado))
        {
            return encabezado;
        }

        StringValues autorizacion = contexto.Request.Headers.Authorization;
        var valor = autorizacion.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(valor)
            && valor.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return valor["Bearer ".Length..].Trim();
        }

        return null;
    }
}
