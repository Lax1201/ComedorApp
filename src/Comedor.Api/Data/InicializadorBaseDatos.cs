using Comedor.Api.Configuracion;
using Comedor.Api.Entities;
using Comedor.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Data;

/// <summary>
/// Migra la base de datos, activa WAL y crea datos DEMO solo en desarrollo.
/// Se ejecuta antes de que la cola de impresión empiece a trabajar.
/// </summary>
public sealed class InicializadorBaseDatos
{
    private readonly ComedorDbContext _db;
    private readonly RutasComedor _rutas;
    private readonly ComedorOptions _opciones;
    private readonly IWebHostEnvironment _entorno;
    private readonly AdminAuthService _admin;
    private readonly ILogger<InicializadorBaseDatos> _log;

    public InicializadorBaseDatos(
        ComedorDbContext db,
        RutasComedor rutas,
        ComedorOptions opciones,
        IWebHostEnvironment entorno,
        AdminAuthService admin,
        ILogger<InicializadorBaseDatos> log)
    {
        _db = db;
        _rutas = rutas;
        _opciones = opciones;
        _entorno = entorno;
        _admin = admin;
        _log = log;
    }

    public async Task InicializarAsync(CancellationToken ct)
    {
        _rutas.CrearDirectorios();

        await _db.Database.MigrateAsync(ct);

        string? modoWal;
        await _db.Database.OpenConnectionAsync(ct);
        try
        {
            await using (var comando = _db.Database.GetDbConnection().CreateCommand())
            {
                comando.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=10000;";
                await comando.ExecuteNonQueryAsync(ct);
            }

            await using (var comandoModo = _db.Database.GetDbConnection().CreateCommand())
            {
                comandoModo.CommandText = "PRAGMA journal_mode;";
                modoWal = (string?)await comandoModo.ExecuteScalarAsync(ct);
            }
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }

        _log.LogInformation("Base de datos lista en {Ruta}. journal_mode={Modo}.", _rutas.RutaBaseDatos, modoWal);

        await _admin.InicializarAsync(ct);
        await SembrarDemoAsync(ct);
    }

    private async Task SembrarDemoAsync(CancellationToken ct)
    {
        if (!_entorno.IsDevelopment() || !_opciones.SeedDemo)
        {
            return;
        }

        if (await _db.Productos.AnyAsync(ct)
            || await _db.Categorias.AnyAsync(c => c.Nombre.StartsWith("DEMO"), ct))
        {
            return;
        }

        _log.LogInformation("Sembrando catálogo DEMO de desarrollo (precios ficticios, no reales).");

        var desayunos = new Categoria { Nombre = "DEMO Desayunos", Orden = 1, Activa = true };
        var bebidas = new Categoria { Nombre = "DEMO Bebidas", Orden = 2, Activa = true };

        var gallopinto = new Producto { Categoria = desayunos, Nombre = "DEMO Gallopinto", Unidad = "porción", PrecioCentavos = 3500, Orden = 1 };
        var huevos = new Producto
        {
            Categoria = desayunos,
            Nombre = "DEMO Huevos fritos",
            Unidad = "orden",
            PrecioCentavos = 2500,
            Orden = 2,
            OpcionesPreparacion = ["Revuelto", "Entero yema suave", "Entero yema dura"],
        };
        var queso = new Producto
        {
            Categoria = desayunos,
            Nombre = "DEMO Queso frito",
            Unidad = "porción",
            PrecioCentavos = 3000,
            Orden = 3,
            OpcionesPreparacion = ["Crudo", "Frito"],
        };
        var pan = new Producto { Categoria = desayunos, Nombre = "DEMO Pan", Unidad = "unidad", PrecioCentavos = 500, Orden = 4 };
        var cafe = new Producto { Categoria = bebidas, Nombre = "DEMO Café", Unidad = "taza", PrecioCentavos = 1500, Orden = 1 };
        var jugo = new Producto { Categoria = bebidas, Nombre = "DEMO Jugo natural", Unidad = "vaso", PrecioCentavos = 2000, Orden = 2 };

        _db.Categorias.AddRange(desayunos, bebidas);
        _db.Productos.AddRange(gallopinto, huevos, queso, pan, cafe, jugo);
        await _db.SaveChangesAsync(ct);

        _db.PlantillasPedido.AddRange(
            new PlantillaPedido
            {
                Nombre = "DEMO Desayuno típico",
                Activa = true,
                Orden = 1,
                Detalles =
                [
                    new PlantillaPedidoDetalle { ProductoId = gallopinto.Id, Cantidad = 1 },
                    new PlantillaPedidoDetalle { ProductoId = huevos.Id, Cantidad = 1 },
                    new PlantillaPedidoDetalle { ProductoId = pan.Id, Cantidad = 2 },
                    new PlantillaPedidoDetalle { ProductoId = cafe.Id, Cantidad = 1 },
                ],
            },
            new PlantillaPedido
            {
                Nombre = "DEMO Desayuno ligero",
                Activa = true,
                Orden = 2,
                Detalles =
                [
                    new PlantillaPedidoDetalle { ProductoId = pan.Id, Cantidad = 2 },
                    new PlantillaPedidoDetalle { ProductoId = cafe.Id, Cantidad = 1 },
                ],
            });

        await _db.SaveChangesAsync(ct);
    }
}
