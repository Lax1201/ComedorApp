using System.Reflection;
using Comedor.Api.Configuracion;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Comedor.Api.Services;
using Comedor.Printing;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(
            "/api/admin/login",
            async (HttpRequest solicitudHttp, HttpContext contexto, AdminAuthService auth, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<LoginAdminSolicitud>(solicitudHttp, ct);
                if (error is not null)
                {
                    return error;
                }

                if (solicitud is null)
                {
                    return ApiHttp.Problema(400, "Solicitud inválida", "Falta el PIN administrativo.");
                }

                var ip = contexto.Connection.RemoteIpAddress?.ToString() ?? "local";
                var resultado = await auth.LoginAsync(solicitud.Pin, ip, ct);
                if (!resultado.Exito || resultado.Token is null || resultado.ExpiraEn is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo iniciar sesión",
                        resultado.Detalle ?? "Revise el PIN.");
                }

                return Results.Ok(new LoginAdminRespuesta(resultado.Token, resultado.ExpiraEn.Value));
            });

        app.MapPost(
            "/api/admin/logout",
            (HttpContext contexto, AdminSessionStore sesiones) =>
            {
                sesiones.Revocar(ObtenerToken(contexto));
                return Results.NoContent();
            });

        app.MapGet(
            "/api/admin/categorias",
            async (ComedorDbContext db, CancellationToken ct) =>
            {
                var categorias = await db.Categorias
                    .AsNoTracking()
                    .OrderBy(c => c.Orden)
                    .ThenBy(c => c.Nombre)
                    .Select(c => new CategoriaDto(c.Id, c.Nombre, c.Orden, c.Activa))
                    .ToListAsync(ct);

                return Results.Ok(categorias);
            });

        app.MapPost(
            "/api/admin/categorias",
            async (HttpRequest http, ComedorDbContext db, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarCategoriaSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = ValidarCategoria(solicitud);
                if (validacion is not null)
                {
                    return validacion;
                }

                var categoria = new Categoria
                {
                    Nombre = solicitud!.Nombre!.Trim(),
                    Orden = solicitud.Orden,
                    Activa = solicitud.Activa,
                };

                db.Categorias.Add(categoria);
                await db.SaveChangesAsync(ct);

                return Results.Created(
                    $"/api/admin/categorias/{categoria.Id}",
                    new CategoriaDto(categoria.Id, categoria.Nombre, categoria.Orden, categoria.Activa));
            });

        app.MapPut(
            "/api/admin/categorias/{id:int}",
            async (int id, HttpRequest http, ComedorDbContext db, CancellationToken ct) =>
            {
                var categoria = await db.Categorias.SingleOrDefaultAsync(c => c.Id == id, ct);
                if (categoria is null)
                {
                    return ApiHttp.Problema(404, "Categoría no encontrada", "No existe esa categoría.");
                }

                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarCategoriaSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = ValidarCategoria(solicitud);
                if (validacion is not null)
                {
                    return validacion;
                }

                categoria.Nombre = solicitud!.Nombre!.Trim();
                categoria.Orden = solicitud.Orden;
                categoria.Activa = solicitud.Activa;
                await db.SaveChangesAsync(ct);

                return Results.Ok(new CategoriaDto(categoria.Id, categoria.Nombre, categoria.Orden, categoria.Activa));
            });

        app.MapDelete(
            "/api/admin/categorias/{id:int}",
            async (int id, ComedorDbContext db, CancellationToken ct) =>
            {
                var categoria = await db.Categorias.SingleOrDefaultAsync(c => c.Id == id, ct);
                if (categoria is null)
                {
                    return ApiHttp.Problema(404, "Categoría no encontrada", "No existe esa categoría.");
                }

                if (await db.Productos.AnyAsync(p => p.CategoriaId == id, ct))
                {
                    return ApiHttp.Problema(
                        409,
                        "Categoría con productos",
                        "No se puede eliminar una categoría que tiene productos. Desactívela en su lugar.");
                }

                db.Categorias.Remove(categoria);
                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            });

        app.MapGet(
            "/api/admin/productos",
            async (ComedorDbContext db, CancellationToken ct) =>
            {
                var productos = await db.Productos
                    .AsNoTracking()
                    .Include(p => p.Categoria)
                    .OrderBy(p => p.Orden)
                    .ThenBy(p => p.Categoria!.Orden)
                    .ThenBy(p => p.Nombre)
                    .ToListAsync(ct);

                return Results.Ok(productos.Select(MapearProducto).ToArray());
            });

        app.MapPost(
            "/api/admin/productos",
            async (HttpRequest http, ComedorDbContext db, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarProductoSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = await ValidarProductoAsync(solicitud, db, ct);
                if (validacion is not null)
                {
                    return validacion;
                }

                var producto = new Producto
                {
                    CategoriaId = solicitud!.CategoriaId,
                    Nombre = solicitud.Nombre!.Trim(),
                    Unidad = solicitud.Unidad!.Trim(),
                    PrecioCentavos = solicitud.PrecioCentavos,
                    Activo = solicitud.Activo,
                    Orden = solicitud.Orden,
                    OpcionesPreparacion = NormalizarOpcionesPreparacion(solicitud.OpcionesPreparacion),
                };

                db.Productos.Add(producto);
                await db.SaveChangesAsync(ct);
                await db.Entry(producto).Reference(p => p.Categoria).LoadAsync(ct);

                return Results.Created(
                    $"/api/admin/productos/{producto.Id}",
                    MapearProducto(producto));
            });

        app.MapPut(
            "/api/admin/productos/{id:int}",
            async (int id, HttpRequest http, ComedorDbContext db, CancellationToken ct) =>
            {
                var producto = await db.Productos
                    .Include(p => p.Categoria)
                    .SingleOrDefaultAsync(p => p.Id == id, ct);
                if (producto is null)
                {
                    return ApiHttp.Problema(404, "Producto no encontrado", "No existe ese producto.");
                }

                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarProductoSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = await ValidarProductoAsync(solicitud, db, ct);
                if (validacion is not null)
                {
                    return validacion;
                }

                producto.CategoriaId = solicitud!.CategoriaId;
                producto.Nombre = solicitud.Nombre!.Trim();
                producto.Unidad = solicitud.Unidad!.Trim();
                producto.PrecioCentavos = solicitud.PrecioCentavos;
                producto.Activo = solicitud.Activo;
                producto.Orden = solicitud.Orden;
                producto.OpcionesPreparacion = NormalizarOpcionesPreparacion(solicitud.OpcionesPreparacion);
                await db.SaveChangesAsync(ct);
                await db.Entry(producto).Reference(p => p.Categoria).LoadAsync(ct);

                return Results.Ok(MapearProducto(producto));
            });

        app.MapPost(
            "/api/admin/productos/{id:int}/imagen",
            async (int id, HttpRequest http, ProductosImagenService servicio, CancellationToken ct) =>
            {
                var resultado = await servicio.SubirAsync(
                    id,
                    http.ContentType,
                    http.Body,
                    http.ContentLength,
                    ct);
                if (resultado.Producto is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo subir la imagen",
                        resultado.Detalle ?? "Revise la imagen.");
                }

                return Results.Ok(resultado.Producto);
            });

        app.MapDelete(
            "/api/admin/productos/{id:int}/imagen",
            async (int id, ProductosImagenService servicio, CancellationToken ct) =>
            {
                var resultado = await servicio.EliminarAsync(id, ct);
                if (resultado.Producto is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo quitar la imagen",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                return Results.Ok(resultado.Producto);
            });

        app.MapGet(
            "/api/admin/plantillas",
            async (ComedorDbContext db, CancellationToken ct) =>
            {
                var plantillas = await db.PlantillasPedido
                    .AsNoTracking()
                    .Include(p => p.Detalles)
                    .ThenInclude(d => d.Producto)
                    .OrderBy(p => p.Orden)
                    .ThenBy(p => p.Nombre)
                    .ToListAsync(ct);

                return Results.Ok(plantillas.Select(MapearPlantilla).ToArray());
            });

        app.MapPost(
            "/api/admin/plantillas",
            async (HttpRequest http, ComedorDbContext db, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarPlantillaSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = await ValidarPlantillaAsync(solicitud, db, ct);
                if (validacion is not null)
                {
                    return validacion;
                }

                var plantilla = new PlantillaPedido
                {
                    Nombre = solicitud!.Nombre!.Trim(),
                    Activa = solicitud.Activa,
                    Orden = solicitud.Orden,
                    Detalles = solicitud.Componentes!
                        .Select(c => new PlantillaPedidoDetalle
                        {
                            ProductoId = c.ProductoId,
                            Cantidad = c.Cantidad,
                        })
                        .ToList(),
                };

                db.PlantillasPedido.Add(plantilla);
                await db.SaveChangesAsync(ct);

                var guardada = await CargarPlantillaAsync(db, plantilla.Id, ct);
                return Results.Created($"/api/admin/plantillas/{plantilla.Id}", MapearPlantilla(guardada!));
            });

        app.MapPut(
            "/api/admin/plantillas/{id:int}",
            async (int id, HttpRequest http, ComedorDbContext db, CancellationToken ct) =>
            {
                var plantilla = await db.PlantillasPedido
                    .Include(p => p.Detalles)
                    .SingleOrDefaultAsync(p => p.Id == id, ct);
                if (plantilla is null)
                {
                    return ApiHttp.Problema(404, "Plantilla no encontrada", "No existe esa plantilla.");
                }

                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarPlantillaSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = await ValidarPlantillaAsync(solicitud, db, ct);
                if (validacion is not null)
                {
                    return validacion;
                }

                db.PlantillaPedidoDetalles.RemoveRange(plantilla.Detalles);
                plantilla.Detalles.Clear();
                plantilla.Nombre = solicitud!.Nombre!.Trim();
                plantilla.Activa = solicitud.Activa;
                plantilla.Orden = solicitud.Orden;
                foreach (var componente in solicitud.Componentes!)
                {
                    plantilla.Detalles.Add(new PlantillaPedidoDetalle
                    {
                        ProductoId = componente.ProductoId,
                        Cantidad = componente.Cantidad,
                    });
                }

                await db.SaveChangesAsync(ct);
                var guardada = await CargarPlantillaAsync(db, plantilla.Id, ct);
                return Results.Ok(MapearPlantilla(guardada!));
            });

        app.MapDelete(
            "/api/admin/plantillas/{id:int}",
            async (int id, ComedorDbContext db, CancellationToken ct) =>
            {
                var plantilla = await db.PlantillasPedido
                    .Include(p => p.Detalles)
                    .SingleOrDefaultAsync(p => p.Id == id, ct);
                if (plantilla is null)
                {
                    return ApiHttp.Problema(404, "Plantilla no encontrada", "No existe esa plantilla.");
                }

                db.PlantillasPedido.Remove(plantilla);
                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            });

        app.MapGet(
            "/api/admin/estado",
            async (
                ComedorDbContext db,
                RutasComedor rutas,
                BackupsOptions backups,
                IPrinterTransport transporte,
                InicioServidor inicio,
                RelojComedor reloj,
                CancellationToken ct) =>
            {
                PrinterHealth salud;
                try
                {
                    salud = await transporte.GetHealthAsync(ct);
                }
                catch (Exception ex)
                {
                    salud = new PrinterHealth(PrinterHealthState.NoDisponible, ex.Message);
                }

                var directorioRespaldos = string.IsNullOrWhiteSpace(backups.Directorio)
                    ? rutas.DirectorioRespaldos
                    : Path.GetFullPath(backups.Directorio);

                var ultimoRespaldo = Directory.Exists(directorioRespaldos)
                    ? Directory.GetFiles(directorioRespaldos, "comedor-*.db")
                        .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                        .FirstOrDefault()
                    : null;

                DateTimeOffset? fechaUltimo = ultimoRespaldo is null
                    ? null
                    : new DateTimeOffset(File.GetLastWriteTime(ultimoRespaldo));

                var infoDb = new FileInfo(rutas.RutaBaseDatos);
                var fechaOperativa = reloj.FechaOperativaActual();

                var colaPendiente = await db.TrabajosImpresion.CountAsync(t => t.Estado == EstadoImpresion.PENDIENTE, ct);
                var colaEnProceso = await db.TrabajosImpresion.CountAsync(t => t.Estado == EstadoImpresion.EN_PROCESO, ct);
                var colaEnviada = await db.TrabajosImpresion.CountAsync(t => t.Estado == EstadoImpresion.ENVIADO, ct);
                var ordenesHoy = await db.Comandas.CountAsync(c => c.FechaOperativa == fechaOperativa, ct);
                var totalHoy = await db.Comandas
                    .Where(c => c.FechaOperativa == fechaOperativa)
                    .SumAsync(c => (long?)c.TotalCentavos, ct) ?? 0;

                var version = typeof(AdminEndpoints).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
                var indice = version.IndexOf('+');
                if (indice >= 0)
                {
                    version = version[..indice];
                }

                return Results.Ok(new EstadoAdminRespuesta(
                    version,
                    (long)inicio.Uptime.TotalSeconds,
                    infoDb.Exists ? infoDb.Length : 0,
                    ultimoRespaldo,
                    fechaUltimo,
                    new SaludRespuesta(salud.Estado.ToString(), salud.Detalle, salud.RawFlagsHex),
                    colaPendiente,
                    colaEnProceso,
                    colaEnviada,
                    ordenesHoy,
                    totalHoy,
                    await db.Categorias.CountAsync(ct),
                    await db.Productos.CountAsync(ct),
                    await db.PlantillasPedido.CountAsync(ct)));
            });

        app.MapPost(
            "/api/admin/impresion/prueba",
            async (HttpRequest http, PrintTestService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<PruebaImpresionSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                if (solicitud is null || string.IsNullOrWhiteSpace(solicitud.Tipo)
                    || !TiposPruebaImpresion.Validos.Contains(solicitud.Tipo, StringComparer.Ordinal))
                {
                    return ApiHttp.Problema(
                        400,
                        "Solicitud inválida",
                        $"Tipo de prueba no válido. Use: {string.Join(", ", TiposPruebaImpresion.Validos)}.");
                }

                var resultado = await servicio.EnviarPruebaAsync(solicitud.Tipo, ct);
                if (!resultado.Exito)
                {
                    return ApiHttp.Problema(
                        502,
                        "No se pudo enviar la prueba a la impresora",
                        resultado.MensajeError ?? "El transporte no pudo enviar la prueba.");
                }

                var prueba = resultado.Prueba!;
                return Results.Accepted(
                    $"/api/admin/impresion/prueba/{prueba.IdPrueba}",
                    new PruebaEnviadaRespuesta(prueba.IdPrueba, prueba.IdTransporte, prueba.Estado));
            });

        app.MapGet(
            "/api/admin/impresion/prueba/{idPrueba:guid}",
            (Guid idPrueba, PrintTestService servicio) =>
            {
                var prueba = servicio.Obtener(idPrueba);
                return prueba is null
                    ? ApiHttp.Problema(
                        404,
                        "Prueba no encontrada",
                        "La prueba no existe o fue descartada de la memoria.")
                    : Results.Ok(prueba);
            });

        app.MapPost(
            "/api/admin/respaldo",
            async (BackupService servicio, CancellationToken ct) =>
            {
                var respaldo = await servicio.CrearRespaldoAsync(ct);
                return Results.Ok(respaldo);
            });

        app.MapGet(
            "/api/admin/creditos/clientes",
            async (CreditosService creditos, CancellationToken ct) =>
            {
                return Results.Ok(await creditos.ListarClientesAsync(soloActivos: false, ct));
            });

        app.MapPost(
            "/api/admin/creditos/clientes",
            async (HttpRequest http, ComedorDbContext db, CreditosService creditos, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarClienteCreditoSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = await ValidarClienteCreditoAsync(solicitud, db, null, ct);
                if (validacion is not null)
                {
                    return validacion;
                }

                var cliente = new ClienteCredito
                {
                    Nombre = solicitud!.Nombre!.Trim(),
                    Nota = string.IsNullOrWhiteSpace(solicitud.Nota) ? null : solicitud.Nota.Trim(),
                    Activo = solicitud.Activo,
                    FechaCreacion = DateTime.UtcNow,
                };
                db.ClientesCredito.Add(cliente);
                await db.SaveChangesAsync(ct);

                var detalle = await creditos.ObtenerClienteAsync(cliente.Id, ct);
                return Results.Created($"/api/admin/creditos/clientes/{cliente.Id}", detalle!.Cliente);
            });

        app.MapPut(
            "/api/admin/creditos/clientes/{id:int}",
            async (int id, HttpRequest http, ComedorDbContext db, CreditosService creditos, CancellationToken ct) =>
            {
                var cliente = await db.ClientesCredito.SingleOrDefaultAsync(c => c.Id == id, ct);
                if (cliente is null)
                {
                    return ApiHttp.Problema(404, "Cliente no encontrado", "No existe un cliente de crédito con ese identificador.");
                }

                var (solicitud, error) = await ApiHttp.LeerJsonAsync<GuardarClienteCreditoSolicitud>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var validacion = await ValidarClienteCreditoAsync(solicitud, db, id, ct);
                if (validacion is not null)
                {
                    return validacion;
                }

                cliente.Nombre = solicitud!.Nombre!.Trim();
                cliente.Nota = string.IsNullOrWhiteSpace(solicitud.Nota) ? null : solicitud.Nota.Trim();
                cliente.Activo = solicitud.Activo;
                await db.SaveChangesAsync(ct);

                var detalle = await creditos.ObtenerClienteAsync(cliente.Id, ct);
                return Results.Ok(detalle!.Cliente);
            });

        app.MapPost(
            "/api/admin/gastos/{id:guid}/anular",
            async (Guid id, HttpRequest http, GastosService servicio, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonOpcionalAsync<AnularGastoRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var resultado = await servicio.AnularAsync(id, solicitud?.Motivo, ct);
                if (resultado.Gasto is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo anular el gasto",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                return Results.Ok(resultado.Gasto);
            });

        app.MapPost(
            "/api/admin/creditos/abonos/{abonoId:guid}/anular",
            async (Guid abonoId, HttpRequest http, CreditosService creditos, CancellationToken ct) =>
            {
                var (solicitud, error) = await ApiHttp.LeerJsonOpcionalAsync<AnularAbonoRequest>(http, ct);
                if (error is not null)
                {
                    return error;
                }

                var resultado = await creditos.AnularAbonoAsync(abonoId, solicitud?.Motivo, ct);
                if (resultado.Respuesta is null)
                {
                    return ApiHttp.Problema(
                        resultado.Codigo,
                        resultado.Titulo ?? "No se pudo anular el abono",
                        resultado.Detalle ?? "Revise la solicitud.");
                }

                return Results.Ok(resultado.Respuesta);
            });

        return app;
    }

    private static async Task<IResult?> ValidarClienteCreditoAsync(
        GuardarClienteCreditoSolicitud? solicitud,
        ComedorDbContext db,
        int? idExcluir,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El cuerpo es obligatorio.");
        }

        var nombre = solicitud.Nombre?.Trim() ?? string.Empty;
        if (nombre.Length is < 1 or > 80 || nombre.Any(char.IsControl))
        {
            return ApiHttp.Problema(
                400,
                "Solicitud inválida",
                "El nombre del cliente de crédito es obligatorio y debe tener entre 1 y 80 caracteres.");
        }

        var nota = solicitud.Nota?.Trim();
        if (nota is { Length: > 150 })
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "La nota no puede superar 150 caracteres.");
        }

        var existentes = await db.ClientesCredito
            .AsNoTracking()
            .Select(c => new { c.Id, c.Nombre })
            .ToListAsync(ct);
        if (existentes.Any(c => (idExcluir is null || c.Id != idExcluir) && string.Equals(c.Nombre, nombre, StringComparison.OrdinalIgnoreCase)))
        {
            return ApiHttp.Problema(409, "Cliente duplicado", "Ya existe un cliente de crédito con ese nombre.");
        }

        return null;
    }

    private static IResult? ValidarCategoria(GuardarCategoriaSolicitud? solicitud)
    {
        if (solicitud is null)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El cuerpo es obligatorio.");
        }

        var nombre = solicitud.Nombre?.Trim() ?? string.Empty;
        if (nombre.Length is < 1 or > 80)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El nombre de la categoría debe tener entre 1 y 80 caracteres.");
        }

        if (solicitud.Orden is < 0 or > 100_000)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El orden debe estar entre 0 y 100000.");
        }

        return null;
    }

    private static async Task<IResult?> ValidarProductoAsync(
        GuardarProductoSolicitud? solicitud,
        ComedorDbContext db,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El cuerpo es obligatorio.");
        }

        if (!await db.Categorias.AnyAsync(c => c.Id == solicitud.CategoriaId, ct))
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "La categoría indicada no existe.");
        }

        var nombre = solicitud.Nombre?.Trim() ?? string.Empty;
        var unidad = solicitud.Unidad?.Trim() ?? string.Empty;
        if (nombre.Length is < 1 or > 120)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El nombre del producto debe tener entre 1 y 120 caracteres.");
        }

        if (unidad.Length is < 1 or > 30)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "La unidad debe tener entre 1 y 30 caracteres.");
        }

        if (solicitud.PrecioCentavos is < 0 or > 100_000_000)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El precio debe estar entre C$ 0.00 y C$ 1,000,000.00.");
        }

        if (solicitud.Orden is < 0 or > 100_000)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El orden debe estar entre 0 y 100000.");
        }

        var opciones = NormalizarOpcionesPreparacion(solicitud.OpcionesPreparacion);
        if (opciones.Count > 12)
        {
            return ApiHttp.Problema(
                400,
                "Solicitud inválida",
                "Un producto no puede tener más de 12 opciones de preparación.");
        }

        if (opciones.Any(opcion => opcion.Length > 40))
        {
            return ApiHttp.Problema(
                400,
                "Solicitud inválida",
                "Cada opción de preparación debe tener 40 caracteres como máximo.");
        }

        return null;
    }

    private static List<string> NormalizarOpcionesPreparacion(IReadOnlyList<string>? opciones)
    {
        if (opciones is null)
        {
            return [];
        }

        return opciones
            .Select(opcion => (opcion ?? string.Empty).Trim())
            .Where(opcion => opcion.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<IResult?> ValidarPlantillaAsync(
        GuardarPlantillaSolicitud? solicitud,
        ComedorDbContext db,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El cuerpo es obligatorio.");
        }

        var nombre = solicitud.Nombre?.Trim() ?? string.Empty;
        if (nombre.Length is < 1 or > 120)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El nombre de la plantilla debe tener entre 1 y 120 caracteres.");
        }

        if (solicitud.Orden is < 0 or > 100_000)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "El orden debe estar entre 0 y 100000.");
        }

        if (solicitud.Componentes is null || solicitud.Componentes.Count == 0)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "La plantilla debe tener al menos un componente.");
        }

        if (solicitud.Componentes.Count > 100)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "La plantilla no puede tener más de 100 componentes.");
        }

        if (solicitud.Componentes.Select(c => c.ProductoId).Distinct().Count() != solicitud.Componentes.Count)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "No repita el mismo producto en la plantilla.");
        }

        var ids = solicitud.Componentes.Select(c => c.ProductoId).ToArray();
        var existentes = await db.Productos.CountAsync(p => ids.Contains(p.Id), ct);
        if (existentes != ids.Length)
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "Uno o más productos de la plantilla no existen.");
        }

        if (solicitud.Componentes.Any(c => c.Cantidad is < 1 or > 99))
        {
            return ApiHttp.Problema(400, "Solicitud inválida", "Las cantidades deben estar entre 1 y 99.");
        }

        return null;
    }

    private static ProductoDto MapearProducto(Producto producto)
    {
        return new ProductoDto(
            producto.Id,
            producto.CategoriaId,
            producto.Categoria?.Nombre ?? string.Empty,
            producto.Nombre,
            producto.Unidad,
            producto.PrecioCentavos,
            producto.Activo,
            producto.Orden,
            producto.OpcionesPreparacion,
            ProductosImagenService.ObtenerImagenUrl(producto.ImagenArchivo));
    }

    private static PlantillaDto MapearPlantilla(PlantillaPedido plantilla)
    {
        var componentes = plantilla.Detalles
            .OrderBy(d => d.Id)
            .Select(d => new ComponentePlantillaDto(
                d.ProductoId,
                d.Producto?.Nombre ?? "(producto)",
                d.Producto?.PrecioCentavos ?? 0,
                d.Cantidad))
            .ToArray();

        var total = componentes.Sum(c => c.PrecioCentavos * c.Cantidad);
        return new PlantillaDto(
            plantilla.Id,
            plantilla.Nombre,
            plantilla.Activa,
            plantilla.Orden,
            total,
            componentes);
    }

    private static async Task<PlantillaPedido?> CargarPlantillaAsync(
        ComedorDbContext db,
        int id,
        CancellationToken ct)
    {
        return await db.PlantillasPedido
            .AsNoTracking()
            .Include(p => p.Detalles)
            .ThenInclude(d => d.Producto)
            .SingleOrDefaultAsync(p => p.Id == id, ct);
    }

    private static string? ObtenerToken(HttpContext contexto)
    {
        var token = contexto.Request.Headers["X-Comedor-Token"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(token))
        {
            return token;
        }

        var autorizacion = contexto.Request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(autorizacion)
            && autorizacion.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return autorizacion["Bearer ".Length..].Trim();
        }

        return null;
    }
}
