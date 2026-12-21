using System.Text.RegularExpressions;
using Comedor.Api.Configuracion;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed record ResultadoImagenOperacion(
    int Codigo,
    ProductoDto? Producto,
    string? Titulo,
    string? Detalle);

public sealed class ProductosImagenService
{
    public const long TamanoMaximoBytes = 2 * 1024 * 1024;

    private static readonly Regex NombreArchivoRegex = new(
        @"^[a-f0-9]{32}\.(jpg|jpeg|png|webp)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> TiposPermitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
    };

    private readonly ComedorDbContext _db;
    private readonly RutasComedor _rutas;
    private readonly ILogger<ProductosImagenService> _log;

    public ProductosImagenService(
        ComedorDbContext db,
        RutasComedor rutas,
        ILogger<ProductosImagenService> log)
    {
        _db = db;
        _rutas = rutas;
        _log = log;
    }

    public static string? ObtenerImagenUrl(string? archivo)
    {
        return string.IsNullOrWhiteSpace(archivo)
            ? null
            : $"/media/productos/{Uri.EscapeDataString(archivo)}";
    }

    public static bool EsNombreArchivoValido(string? archivo)
    {
        return !string.IsNullOrEmpty(archivo) && NombreArchivoRegex.IsMatch(archivo);
    }

    public static string ObtenerContentType(string archivo)
    {
        return Path.GetExtension(archivo).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream",
        };
    }

    public async Task<ResultadoImagenOperacion> SubirAsync(
        int productoId,
        string? contentType,
        Stream cuerpo,
        long? contentLength,
        CancellationToken ct)
    {
        if (!await _db.Productos.AsNoTracking().AnyAsync(p => p.Id == productoId, ct))
        {
            return Error(404, "Producto no encontrado", "No existe ese producto.");
        }

        var lectura = await LeerImagenAsync(contentType, cuerpo, contentLength, ct);
        if (lectura.Datos is null)
        {
            return Error(400, lectura.Titulo ?? "Imagen inválida", lectura.Detalle ?? "Revise la imagen enviada.");
        }

        await BloqueoComedor.Comandas.WaitAsync(ct);
        try
        {
            var producto = await _db.Productos
                .Include(p => p.Categoria)
                .SingleOrDefaultAsync(p => p.Id == productoId, ct);
            if (producto is null)
            {
                return Error(404, "Producto no encontrado", "No existe ese producto.");
            }

            Directory.CreateDirectory(_rutas.DirectorioImagenesProductos);
            var nombreArchivo = $"{Guid.NewGuid():N}{lectura.Extension}";
            var rutaNueva = Path.Combine(_rutas.DirectorioImagenesProductos, nombreArchivo);
            await File.WriteAllBytesAsync(rutaNueva, lectura.Datos, ct);

            var anterior = producto.ImagenArchivo;
            producto.ImagenArchivo = nombreArchivo;
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch
            {
                BorrarArchivoBestEffort(nombreArchivo);
                throw;
            }

            if (!string.IsNullOrWhiteSpace(anterior) && !string.Equals(anterior, nombreArchivo, StringComparison.Ordinal))
            {
                BorrarArchivoBestEffort(anterior);
            }

            _log.LogInformation(
                "Imagen {Archivo} asignada al producto {ProductoId}.",
                nombreArchivo,
                producto.Id);

            return new ResultadoImagenOperacion(200, MapearProducto(producto), null, null);
        }
        finally
        {
            BloqueoComedor.Comandas.Release();
        }
    }

    public async Task<ResultadoImagenOperacion> EliminarAsync(int productoId, CancellationToken ct)
    {
        await BloqueoComedor.Comandas.WaitAsync(ct);
        try
        {
            var producto = await _db.Productos
                .Include(p => p.Categoria)
                .SingleOrDefaultAsync(p => p.Id == productoId, ct);
            if (producto is null)
            {
                return Error(404, "Producto no encontrado", "No existe ese producto.");
            }

            var anterior = producto.ImagenArchivo;
            if (!string.IsNullOrWhiteSpace(anterior))
            {
                producto.ImagenArchivo = null;
                await _db.SaveChangesAsync(ct);
                BorrarArchivoBestEffort(anterior);
                _log.LogInformation("Imagen eliminada del producto {ProductoId}.", producto.Id);
            }

            return new ResultadoImagenOperacion(200, MapearProducto(producto), null, null);
        }
        finally
        {
            BloqueoComedor.Comandas.Release();
        }
    }

    private static async Task<ResultadoLecturaImagen> LeerImagenAsync(
        string? contentType,
        Stream cuerpo,
        long? contentLength,
        CancellationToken ct)
    {
        var tipo = (contentType ?? string.Empty).Split(';', 2)[0].Trim().ToLowerInvariant();
        if (!TiposPermitidos.Contains(tipo))
        {
            return new ResultadoLecturaImagen(
                null,
                null,
                "Tipo de imagen no permitido",
                "La imagen debe ser JPG, PNG o WebP.");
        }

        if (contentLength is > TamanoMaximoBytes)
        {
            return new ResultadoLecturaImagen(
                null,
                null,
                "Imagen demasiado grande",
                "La imagen no puede superar 2 MB.");
        }

        using var memoria = new MemoryStream();
        var buffer = new byte[81920];
        long total = 0;
        while (true)
        {
            var leidos = await cuerpo.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
            if (leidos == 0)
            {
                break;
            }

            total += leidos;
            if (total > TamanoMaximoBytes)
            {
                return new ResultadoLecturaImagen(
                    null,
                    null,
                    "Imagen demasiado grande",
                    "La imagen no puede superar 2 MB.");
            }

            await memoria.WriteAsync(buffer.AsMemory(0, leidos), ct);
        }

        if (total == 0)
        {
            return new ResultadoLecturaImagen(
                null,
                null,
                "Imagen inválida",
                "El archivo de imagen está vacío.");
        }

        var datos = memoria.ToArray();
        var extension = DetectarExtension(datos, tipo);
        if (extension is null)
        {
            return new ResultadoLecturaImagen(
                null,
                null,
                "Imagen inválida",
                "El contenido del archivo no corresponde a una imagen JPG, PNG o WebP válida.");
        }

        return new ResultadoLecturaImagen(datos, extension, null, null);
    }

    private static string? DetectarExtension(byte[] datos, string tipo)
    {
        return tipo switch
        {
            "image/png" when EsPng(datos) => ".png",
            "image/jpeg" when EsJpeg(datos) => ".jpg",
            "image/webp" when EsWebp(datos) => ".webp",
            _ => null,
        };
    }

    private static bool EsPng(byte[] datos)
    {
        return datos.Length >= 8
               && datos[0] == 0x89
               && datos[1] == 0x50
               && datos[2] == 0x4E
               && datos[3] == 0x47
               && datos[4] == 0x0D
               && datos[5] == 0x0A
               && datos[6] == 0x1A
               && datos[7] == 0x0A;
    }

    private static bool EsJpeg(byte[] datos)
    {
        return datos.Length >= 3
               && datos[0] == 0xFF
               && datos[1] == 0xD8
               && datos[2] == 0xFF;
    }

    private static bool EsWebp(byte[] datos)
    {
        return datos.Length >= 12
               && datos[0] == (byte)'R'
               && datos[1] == (byte)'I'
               && datos[2] == (byte)'F'
               && datos[3] == (byte)'F'
               && datos[8] == (byte)'W'
               && datos[9] == (byte)'E'
               && datos[10] == (byte)'B'
               && datos[11] == (byte)'P';
    }

    private void BorrarArchivoBestEffort(string archivo)
    {
        if (!EsNombreArchivoValido(archivo))
        {
            return;
        }

        try
        {
            var ruta = Path.Combine(_rutas.DirectorioImagenesProductos, Path.GetFileName(archivo));
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "No se pudo eliminar el archivo de imagen {Archivo}.", archivo);
        }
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
            ObtenerImagenUrl(producto.ImagenArchivo));
    }

    private static ResultadoImagenOperacion Error(int codigo, string titulo, string detalle) =>
        new(codigo, null, titulo, detalle);

    private sealed record ResultadoLecturaImagen(
        byte[]? Datos,
        string? Extension,
        string? Titulo,
        string? Detalle);
}
