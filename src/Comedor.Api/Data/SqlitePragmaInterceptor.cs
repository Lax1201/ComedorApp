using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Comedor.Api.Data;

/// <summary>
/// Refuerza foreign_keys y busy_timeout en cada conexión SQLite abierta.
/// WAL se activa una vez al inicializar la base de datos.
/// </summary>
public sealed class SqlitePragmaInterceptor : DbConnectionInterceptor
{
    private const string Pragmas = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=10000;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        Ejecutar(connection);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var comando = connection.CreateCommand();
        comando.CommandText = Pragmas;
        await comando.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Ejecutar(DbConnection connection)
    {
        using var comando = connection.CreateCommand();
        comando.CommandText = Pragmas;
        comando.ExecuteNonQuery();
    }
}
