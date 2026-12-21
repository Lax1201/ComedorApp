using Comedor.Api.Configuracion;
using Comedor.Api.Data;
using Comedor.Api.Entities;
using Comedor.Printing;
using Comedor.Printing.Transports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Comedor.Api.Tests;

public sealed record CatalogoPrueba(
    int CategoriaId,
    int ProductoA,
    int ProductoB,
    int ProductoC,
    int ProductoInactivo,
    int ProductoConOpciones,
    int PlantillaId);

public sealed class ComedorApiFactory : WebApplicationFactory<Program>
{
    private readonly Func<PrintingOptions, IPrinterTransport> _crearTransporte;
    private readonly Action<PrintingOptions>? _configurarImpresion;
    private readonly bool _eliminarAlFinal;

    public ComedorApiFactory(
        string? dataDirectory = null,
        Func<PrintingOptions, IPrinterTransport>? crearTransporte = null,
        Action<PrintingOptions>? configurarImpresion = null,
        bool eliminarAlFinal = true)
    {
        DataDirectory = dataDirectory
            ?? Path.Combine(Path.GetTempPath(), "comedor-api-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);
        _crearTransporte = crearTransporte ?? (opciones => new FileTransport(opciones));
        _configurarImpresion = configurarImpresion;
        _eliminarAlFinal = eliminarAlFinal;
    }

    public string DataDirectory { get; }

    public string RutaBaseDatos => Path.Combine(DataDirectory, "comedor.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuracion) =>
        {
            configuracion.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Comedor:DataDirectory"] = DataDirectory,
                ["Comedor:CargarConfiguracionRuntime"] = "false",
                ["Comedor:SeedDemo"] = "false",
                ["Printing:Transport"] = "File",
                ["Printing:DumpDirectory"] = Path.Combine(DataDirectory, "dumps"),
                ["Printing:JobTimeoutSeconds"] = "1",
                ["Printing:HealthPollSeconds"] = "1",
                ["Printing:EnableTestEndpoints"] = "false",
                ["Admin:PinInicial"] = "2468",
                ["Admin:SesionMinutos"] = "30",
                ["Admin:MaxIntentos"] = "5",
                ["Admin:BloqueoMinutos"] = "5",
                ["Backups:Directorio"] = Path.Combine(DataDirectory, "backups"),
                ["Backups:Retencion"] = "3",
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ComedorOptions>();
            var comedor = new ComedorOptions
            {
                DataDirectory = DataDirectory,
                CargarConfiguracionRuntime = false,
                SeedDemo = false,
                HoraCorteOperativo = "00:00",
                PaginaComandas = 20,
            };
            services.AddSingleton(comedor);

            services.RemoveAll<RutasComedor>();
            services.AddSingleton(new RutasComedor(comedor));

            services.RemoveAll<PrintingOptions>();
            var impresion = new PrintingOptions
            {
                Transport = NombresTransporte.File,
                PrinterName = "AON PR-200",
                Columns = 48,
                CodePage = new CodePageOptions { EscTId = 19, EncodingName = "ibm858" },
                EnableCut = true,
                CutCommandHex = "1D 56 42 03",
                FeedLinesBeforeCut = 4,
                JobTimeoutSeconds = 1,
                HealthPollSeconds = 1,
                StoreName = "Desayunos La Bajada",
                DumpDirectory = Path.Combine(DataDirectory, "dumps"),
                EnableTestEndpoints = false,
            };
            _configurarImpresion?.Invoke(impresion);
            services.AddSingleton(impresion);

            services.RemoveAll<AdminOptions>();
            services.AddSingleton(new AdminOptions
            {
                PinInicial = "2468",
                SesionMinutos = 30,
                MaxIntentos = 5,
                BloqueoMinutos = 5,
            });

            services.RemoveAll<BackupsOptions>();
            services.AddSingleton(new BackupsOptions
            {
                Directorio = Path.Combine(DataDirectory, "backups"),
                Retencion = 3,
                Hora = "00:30",
                Habilitado = false,
                EjecutarAlIniciar = false,
            });

            services.RemoveAll<IPrinterTransport>();
            services.AddSingleton(_crearTransporte(impresion));
        });
    }

    public async Task<CatalogoPrueba> SembrarCatalogoAsync()
    {
        _ = CreateClient();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();

        var existente = await db.Categorias
            .AsNoTracking()
            .Where(c => c.Nombre == "Pruebas")
            .Select(c => c.Id)
            .FirstOrDefaultAsync();

        if (existente != 0)
        {
            var productos = await db.Productos.AsNoTracking()
                .Where(p => p.CategoriaId == existente)
                .ToDictionaryAsync(p => p.Nombre, p => p.Id);
            var plantillaExistente = await db.PlantillasPedido.AsNoTracking()
                .Where(p => p.Nombre == "Combo de prueba")
                .Select(p => p.Id)
                .FirstAsync();

            return new CatalogoPrueba(
                existente,
                productos["Producto A"],
                productos["Producto B"],
                productos["Producto C"],
                productos["Producto inactivo"],
                productos["Producto con opciones"],
                plantillaExistente);
        }

        var categoria = new Categoria { Nombre = "Pruebas", Orden = 1, Activa = true };
        var productoA = new Producto { Categoria = categoria, Nombre = "Producto A", Unidad = "unidad", PrecioCentavos = 1000, Activo = true, Orden = 1 };
        var productoB = new Producto { Categoria = categoria, Nombre = "Producto B", Unidad = "unidad", PrecioCentavos = 2500, Activo = true, Orden = 2 };
        var productoC = new Producto { Categoria = categoria, Nombre = "Producto C", Unidad = "unidad", PrecioCentavos = 500, Activo = true, Orden = 3 };
        var productoInactivo = new Producto { Categoria = categoria, Nombre = "Producto inactivo", Unidad = "unidad", PrecioCentavos = 700, Activo = false, Orden = 4 };
        var productoConOpciones = new Producto
        {
            Categoria = categoria,
            Nombre = "Producto con opciones",
            Unidad = "unidad",
            PrecioCentavos = 1800,
            Activo = true,
            Orden = 5,
            OpcionesPreparacion = ["Revuelto", "Entero yema suave", "Entero yema dura"],
        };

        db.Categorias.Add(categoria);
        db.Productos.AddRange(productoA, productoB, productoC, productoInactivo, productoConOpciones);
        await db.SaveChangesAsync();

        var plantilla = new PlantillaPedido
        {
            Nombre = "Combo de prueba",
            Activa = true,
            Orden = 1,
            Detalles =
            [
                new PlantillaPedidoDetalle { ProductoId = productoA.Id, Cantidad = 1 },
                new PlantillaPedidoDetalle { ProductoId = productoB.Id, Cantidad = 2 },
            ],
        };
        db.PlantillasPedido.Add(plantilla);
        await db.SaveChangesAsync();

        return new CatalogoPrueba(
            categoria.Id,
            productoA.Id,
            productoB.Id,
            productoC.Id,
            productoInactivo.Id,
            productoConOpciones.Id,
            plantilla.Id);
    }

    public ComedorDbContext CrearDbContext()
    {
        var opciones = new DbContextOptionsBuilder<ComedorDbContext>()
            .UseSqlite(SqliteConnectionStringFactory.Crear(RutaBaseDatos))
            .Options;
        return new ComedorDbContext(opciones);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || !_eliminarAlFinal)
        {
            return;
        }

        using (var conexion = new SqliteConnection(SqliteConnectionStringFactory.Crear(RutaBaseDatos)))
        {
            SqliteConnection.ClearPool(conexion);
        }

        try
        {
            if (Directory.Exists(DataDirectory))
            {
                Directory.Delete(DataDirectory, recursive: true);
            }
        }
        catch
        {
            // Windows puede conservar algún handle temporal; no debe fallar la prueba.
        }
    }
}
