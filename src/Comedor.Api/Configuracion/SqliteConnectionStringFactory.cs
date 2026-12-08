using Microsoft.Data.Sqlite;

namespace Comedor.Api.Configuracion;

public static class SqliteConnectionStringFactory
{
    public static string Crear(string rutaBaseDatos)
    {
        var constructor = new SqliteConnectionStringBuilder
        {
            DataSource = rutaBaseDatos,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            DefaultTimeout = 10,
            Pooling = true,
        };

        return constructor.ToString();
    }
}
