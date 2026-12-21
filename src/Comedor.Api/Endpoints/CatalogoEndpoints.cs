using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Endpoints;

public static class CatalogoEndpoints
{
    public static IEndpointRouteBuilder MapCatalogoEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/categorias",
            async (ComedorDbContext db, CancellationToken ct) =>
            {
                var categorias = await db.Categorias
                    .AsNoTracking()
                    .Where(c => c.Activa)
                    .OrderBy(c => c.Orden)
                    .ThenBy(c => c.Nombre)
                    .Select(c => new CategoriaDto(c.Id, c.Nombre, c.Orden, c.Activa))
                    .ToListAsync(ct);

                return Results.Ok(categorias);
            });

        app.MapGet(
            "/api/productos",
            async (int? categoriaId, ComedorDbContext db, CancellationToken ct) =>
            {
                if (categoriaId is <= 0)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", "El filtro categoriaId debe ser mayor que cero.");
                }

                var consulta = db.Productos
                    .AsNoTracking()
                    .Include(p => p.Categoria)
                    .Where(p => p.Activo && p.Categoria!.Activa);

                if (categoriaId is not null)
                {
                    consulta = consulta.Where(p => p.CategoriaId == categoriaId.Value);
                }

                var productos = await consulta
                    .OrderBy(p => p.Orden)
                    .ThenBy(p => p.Categoria!.Orden)
                    .ThenBy(p => p.Nombre)
                    .ToListAsync(ct);

                return Results.Ok(productos
                    .Select(p => new ProductoDto(
                        p.Id,
                        p.CategoriaId,
                        p.Categoria!.Nombre,
                        p.Nombre,
                        p.Unidad,
                        p.PrecioCentavos,
                        p.Activo,
                        p.Orden,
                        p.OpcionesPreparacion,
                        ProductosImagenService.ObtenerImagenUrl(p.ImagenArchivo)))
                    .ToArray());
            });

        app.MapGet(
            "/api/plantillas",
            async (ComedorDbContext db, CancellationToken ct) =>
            {
                var plantillas = await db.PlantillasPedido
                    .AsNoTracking()
                    .Include(p => p.Detalles)
                    .ThenInclude(d => d.Producto)
                    .ThenInclude(p => p!.Categoria)
                    .Where(p => p.Activa)
                    .OrderBy(p => p.Orden)
                    .ThenBy(p => p.Nombre)
                    .ToListAsync(ct);

                var resultado = plantillas
                    .Where(p => p.Detalles.Count > 0
                                && p.Detalles.All(d =>
                                    d.Producto is { Activo: true }
                                    && d.Producto.Categoria is { Activa: true }))
                    .Select(p =>
                    {
                        var componentes = p.Detalles
                            .OrderBy(d => d.Id)
                            .Select(d => new ComponentePlantillaDto(
                                d.ProductoId,
                                d.Producto!.Nombre,
                                d.Producto.PrecioCentavos,
                                d.Cantidad))
                            .ToArray();

                        var total = componentes.Sum(c => c.PrecioCentavos * c.Cantidad);
                        return new PlantillaDto(p.Id, p.Nombre, p.Activa, p.Orden, total, componentes);
                    })
                    .ToArray();

                return Results.Ok(resultado);
            });

        return app;
    }
}
