using System.Reflection;
using Comedor.Api.DTOs;
using Comedor.Api.Services;
using Comedor.Printing;

namespace Comedor.Api.Endpoints;

public static class SaludEndpoints
{
    public static IEndpointRouteBuilder MapSalud(this IEndpointRouteBuilder app)
    {
        var version = typeof(SaludEndpoints).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.1.0";
        var indice = version.IndexOf('+');
        if (indice >= 0)
        {
            version = version[..indice];
        }

        app.MapGet(
            "/api/salud",
            (RelojComedor reloj, PrintingOptions impresion) => Results.Ok(new SaludGeneralRespuesta(
                true,
                version,
                DateTimeOffset.Now,
                reloj.FechaOperativaActual(),
                impresion.StoreName)));

        return app;
    }
}
