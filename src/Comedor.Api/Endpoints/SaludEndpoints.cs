using System.Reflection;
using Comedor.Api.DTOs;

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
            () => Results.Ok(new SaludGeneralRespuesta(true, version, DateTimeOffset.Now)));

        return app;
    }
}
