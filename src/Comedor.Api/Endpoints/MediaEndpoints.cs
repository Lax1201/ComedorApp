using Comedor.Api.Configuracion;
using Comedor.Api.Services;

namespace Comedor.Api.Endpoints;

public static class MediaEndpoints
{
    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/media/productos/{archivo}",
            (string archivo, RutasComedor rutas, HttpContext contexto) =>
            {
                if (!ProductosImagenService.EsNombreArchivoValido(archivo))
                {
                    return Results.NotFound();
                }

                var ruta = Path.Combine(rutas.DirectorioImagenesProductos, archivo);
                if (!File.Exists(ruta))
                {
                    return Results.NotFound();
                }

                contexto.Response.Headers.CacheControl = "public, max-age=604800, immutable";
                return Results.File(ruta, ProductosImagenService.ObtenerContentType(archivo));
            });

        return app;
    }
}
