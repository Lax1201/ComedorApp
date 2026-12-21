using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Comedor.Api.DTOs;

namespace Comedor.Api.Tests;

public sealed class ProductosImagenApiTests
{
    private static readonly byte[] PngMinimo = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private static readonly byte[] JpegMinimo =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01,
        0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
    ];

    private static readonly byte[] WebpMinimo =
    [
        (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0x10, 0x00, 0x00, 0x00,
        (byte)'W', (byte)'E', (byte)'B', (byte)'P', (byte)'V', (byte)'P', (byte)'8', (byte)' ',
        0x00, 0x00, 0x00, 0x00,
    ];

    [Fact]
    public async Task Imagen_RequiereTokenYRechazaTipoTamanoContenidoEIdInvalido()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);

        var sinToken = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            $"/api/admin/productos/{catalogo.ProductoA}/imagen",
            null,
            PngMinimo,
            "image/png"));
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);

        var sinTokenEliminar = await client.SendAsync(SolicitudImagen(
            HttpMethod.Delete,
            $"/api/admin/productos/{catalogo.ProductoA}/imagen",
            null,
            null,
            null));
        Assert.Equal(HttpStatusCode.Unauthorized, sinTokenEliminar.StatusCode);

        var tipoInvalido = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            $"/api/admin/productos/{catalogo.ProductoA}/imagen",
            token,
            PngMinimo,
            "text/plain"));
        await AssertProblemaAsync(tipoInvalido, HttpStatusCode.BadRequest, "imagen");

        var magiaInvalida = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            $"/api/admin/productos/{catalogo.ProductoA}/imagen",
            token,
            JpegMinimo,
            "image/png"));
        await AssertProblemaAsync(magiaInvalida, HttpStatusCode.BadRequest, "imagen");

        var vacia = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            $"/api/admin/productos/{catalogo.ProductoA}/imagen",
            token,
            [],
            "image/png"));
        await AssertProblemaAsync(vacia, HttpStatusCode.BadRequest, "imagen");

        var grande = new byte[(2 * 1024 * 1024) + 1];
        PngMinimo.CopyTo(grande, 0);
        var demasiadoGrande = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            $"/api/admin/productos/{catalogo.ProductoA}/imagen",
            token,
            grande,
            "image/png"));
        await AssertProblemaAsync(demasiadoGrande, HttpStatusCode.BadRequest, "2 MB");

        var inexistente = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            "/api/admin/productos/999999/imagen",
            token,
            PngMinimo,
            "image/png"));
        await AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, "producto");

        var eliminarInexistente = await client.SendAsync(SolicitudImagen(
            HttpMethod.Delete,
            "/api/admin/productos/999999/imagen",
            token,
            null,
            null));
        await AssertProblemaAsync(eliminarInexistente, HttpStatusCode.NotFound, "producto");

        var mediaInvalida = await client.GetAsync("/media/productos/archivo-invalido.png");
        Assert.Equal(HttpStatusCode.NotFound, mediaInvalida.StatusCode);

        var traversal = await client.GetAsync("/media/productos/..%2F..%2Fcomedor.db");
        Assert.Equal(HttpStatusCode.NotFound, traversal.StatusCode);
    }

    [Fact]
    public async Task Imagen_SubirReemplazarConsultarYEliminar()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var urlImagen = $"/api/admin/productos/{catalogo.ProductoA}/imagen";

        var subir = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            urlImagen,
            token,
            PngMinimo,
            "image/png"));
        Assert.Equal(HttpStatusCode.OK, subir.StatusCode);
        var producto = await subir.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.NotNull(producto);
        Assert.NotNull(producto!.ImagenUrl);
        Assert.Matches(@"^/media/productos/[a-f0-9]{32}\.png$", producto.ImagenUrl);
        var archivoPng = Path.GetFileName(producto.ImagenUrl!);
        var rutaPng = Path.Combine(factory.DataDirectory, "media", "productos", archivoPng);
        Assert.True(File.Exists(rutaPng));

        var media = await client.GetAsync(producto.ImagenUrl);
        Assert.Equal(HttpStatusCode.OK, media.StatusCode);
        Assert.Equal("image/png", media.Content.Headers.ContentType?.MediaType);
        Assert.True(media.Headers.CacheControl?.Public);
        Assert.Equal(TimeSpan.FromDays(7), media.Headers.CacheControl?.MaxAge);
        Assert.Contains("immutable", media.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(PngMinimo, await media.Content.ReadAsByteArrayAsync());

        var jpeg = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            urlImagen,
            token,
            JpegMinimo,
            "image/jpeg"));
        Assert.Equal(HttpStatusCode.OK, jpeg.StatusCode);
        var productoJpeg = await jpeg.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.NotNull(productoJpeg);
        Assert.Matches(@"^/media/productos/[a-f0-9]{32}\.jpg$", productoJpeg!.ImagenUrl);
        var archivoJpg = Path.GetFileName(productoJpeg.ImagenUrl!);
        Assert.NotEqual(archivoPng, archivoJpg);
        Assert.False(File.Exists(rutaPng));
        Assert.True(File.Exists(Path.Combine(factory.DataDirectory, "media", "productos", archivoJpg)));
        var mediaAnterior = await client.GetAsync($"/media/productos/{archivoPng}");
        Assert.Equal(HttpStatusCode.NotFound, mediaAnterior.StatusCode);

        var mediaJpeg = await client.GetAsync(productoJpeg.ImagenUrl);
        Assert.Equal(HttpStatusCode.OK, mediaJpeg.StatusCode);
        Assert.Equal("image/jpeg", mediaJpeg.Content.Headers.ContentType?.MediaType);
        Assert.Equal(JpegMinimo, await mediaJpeg.Content.ReadAsByteArrayAsync());

        var webp = await client.SendAsync(SolicitudImagen(
            HttpMethod.Post,
            urlImagen,
            token,
            WebpMinimo,
            "image/webp"));
        Assert.Equal(HttpStatusCode.OK, webp.StatusCode);
        var productoWebp = await webp.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.Matches(@"^/media/productos/[a-f0-9]{32}\.webp$", productoWebp!.ImagenUrl);
        Assert.False(File.Exists(Path.Combine(factory.DataDirectory, "media", "productos", archivoJpg)));
        var mediaWebp = await client.GetAsync(productoWebp.ImagenUrl);
        Assert.Equal(HttpStatusCode.OK, mediaWebp.StatusCode);
        Assert.Equal("image/webp", mediaWebp.Content.Headers.ContentType?.MediaType);
        Assert.Equal(WebpMinimo, await mediaWebp.Content.ReadAsByteArrayAsync());

        var actualizar = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Put,
            $"/api/admin/productos/{catalogo.ProductoA}",
            token,
            new
            {
                categoriaId = catalogo.CategoriaId,
                nombre = "Producto A actualizado",
                unidad = "porción",
                precioCentavos = 1100,
                activo = true,
                orden = 5,
                opcionesPreparacion = new[] { "Frito" },
            }));
        Assert.Equal(HttpStatusCode.OK, actualizar.StatusCode);
        var actualizado = await actualizar.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.Equal(productoWebp.ImagenUrl, actualizado!.ImagenUrl);
        var rutaWebp = Path.Combine(
            factory.DataDirectory,
            "media",
            "productos",
            Path.GetFileName(productoWebp.ImagenUrl!));
        Assert.True(File.Exists(rutaWebp));

        var nuevo = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/productos",
            token,
            new
            {
                categoriaId = catalogo.CategoriaId,
                nombre = "Producto con imagen",
                unidad = "unidad",
                precioCentavos = 500,
                activo = true,
                orden = 999,
                opcionesPreparacion = Array.Empty<string>(),
            }));
        Assert.Equal(HttpStatusCode.Created, nuevo.StatusCode);
        var nuevoProducto = await nuevo.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.Null(nuevoProducto!.ImagenUrl);

        var publicos = await client.GetFromJsonAsync<ProductoDto[]>("/api/productos", PruebasHttp.Json);
        var publicoA = Assert.Single(publicos!, p => p.Id == catalogo.ProductoA);
        Assert.Equal(productoWebp.ImagenUrl, publicoA.ImagenUrl);
        var publicoNuevo = Assert.Single(publicos!, p => p.Id == nuevoProducto.Id);
        Assert.Null(publicoNuevo.ImagenUrl);

        var adminProductos = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Get,
            "/api/admin/productos",
            token));
        Assert.Equal(HttpStatusCode.OK, adminProductos.StatusCode);
        var listaAdmin = await adminProductos.Content.ReadFromJsonAsync<ProductoDto[]>(PruebasHttp.Json);
        Assert.Equal(productoWebp.ImagenUrl, Assert.Single(listaAdmin!, p => p.Id == catalogo.ProductoA).ImagenUrl);

        var eliminar = await client.SendAsync(SolicitudImagen(
            HttpMethod.Delete,
            urlImagen,
            token,
            null,
            null));
        Assert.Equal(HttpStatusCode.OK, eliminar.StatusCode);
        var eliminado = await eliminar.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.Null(eliminado!.ImagenUrl);
        Assert.False(File.Exists(rutaWebp));
        var mediaEliminada = await client.GetAsync(productoWebp.ImagenUrl);
        Assert.Equal(HttpStatusCode.NotFound, mediaEliminada.StatusCode);

        var eliminarOtraVez = await client.SendAsync(SolicitudImagen(
            HttpMethod.Delete,
            urlImagen,
            token,
            null,
            null));
        Assert.Equal(HttpStatusCode.OK, eliminarOtraVez.StatusCode);
        var eliminadoOtraVez = await eliminarOtraVez.Content.ReadFromJsonAsync<ProductoDto>(PruebasHttp.Json);
        Assert.Null(eliminadoOtraVez!.ImagenUrl);
    }

    private static HttpRequestMessage SolicitudImagen(
        HttpMethod metodo,
        string url,
        string? token,
        byte[]? contenido,
        string? contentType)
    {
        var solicitud = new HttpRequestMessage(metodo, url);
        if (!string.IsNullOrWhiteSpace(token))
        {
            solicitud.Headers.Add("X-Comedor-Token", token);
        }

        if (contenido is not null)
        {
            solicitud.Content = new ByteArrayContent(contenido);
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                solicitud.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
            }
        }

        return solicitud;
    }

    private static async Task AssertProblemaAsync(
        HttpResponseMessage respuesta,
        HttpStatusCode estado,
        string fragmento)
    {
        Assert.Equal(estado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        var json = await respuesta.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);
        var texto = documento.RootElement.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "";
        if (documento.RootElement.TryGetProperty("detail", out var detail))
        {
            texto += " " + detail.GetString();
        }

        Assert.Contains(fragmento, texto, StringComparison.OrdinalIgnoreCase);
    }
}
