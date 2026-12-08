using Comedor.Api.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Comedor.Api.Data;

/// <summary>Fábrica para las herramientas de migraciones (dotnet ef).</summary>
public sealed class ComedorDbContextFactory : IDesignTimeDbContextFactory<ComedorDbContext>
{
    public ComedorDbContext CreateDbContext(string[] args)
    {
        var ruta = Path.Combine(Path.GetTempPath(), $"comedor-design-{Guid.NewGuid():N}.db");
        var opciones = new DbContextOptionsBuilder<ComedorDbContext>()
            .UseSqlite(SqliteConnectionStringFactory.Crear(ruta))
            .Options;

        return new ComedorDbContext(opciones);
    }
}
