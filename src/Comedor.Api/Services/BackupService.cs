using Comedor.Api.Configuracion;
using Comedor.Api.DTOs;
using Microsoft.Data.Sqlite;

namespace Comedor.Api.Services;

/// <summary>
/// Respaldo consistente de SQLite. Usa SqliteConnection.BackupDatabase (API oficial),
/// verifica integridad, aplica retención y copia opcional a otra ubicación.
/// </summary>
public sealed class BackupService
{
    private readonly RutasComedor _rutas;
    private readonly BackupsOptions _opciones;
    private readonly ILogger<BackupService> _log;

    public BackupService(
        RutasComedor rutas,
        BackupsOptions opciones,
        ILogger<BackupService> log)
    {
        _rutas = rutas;
        _opciones = opciones;
        _log = log;
    }

    public string Directorio =>
        string.IsNullOrWhiteSpace(_opciones.Directorio)
            ? _rutas.DirectorioRespaldos
            : Path.GetFullPath(_opciones.Directorio);

    public async Task<RespaldoRespuesta> CrearRespaldoAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(Directorio);
        var nombre = $"comedor-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db";
        var destino = Path.Combine(Directorio, nombre);

        await using (var origen = new SqliteConnection(
                         SqliteConnectionStringFactory.Crear(_rutas.RutaBaseDatos)))
        {
            await origen.OpenAsync(ct);

            await using var copia = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = destino }.ToString());
            await copia.OpenAsync(ct);

            await Task.Run(() => origen.BackupDatabase(copia), ct);
        }

        await VerificarIntegridadAsync(destino, ct);
        LimpiarArchivosLado(destino);

        if (!string.IsNullOrWhiteSpace(_opciones.CopiaExtraDirectorio))
        {
            try
            {
                Directory.CreateDirectory(_opciones.CopiaExtraDirectorio);
                File.Copy(destino, Path.Combine(_opciones.CopiaExtraDirectorio, nombre), overwrite: true);
            }
            catch (Exception ex)
            {
                _log.LogWarning(
                    ex,
                    "El respaldo principal se creó, pero falló la copia adicional en {Directorio}.",
                    _opciones.CopiaExtraDirectorio);
            }
        }

        AplicarRetencion();

        var info = new FileInfo(destino);
        _log.LogInformation(
            "Respaldo de SQLite creado en {Ruta} ({Tamano} bytes).",
            destino,
            info.Length);

        return new RespaldoRespuesta(destino, info.Length, DateTimeOffset.Now);
    }

    public string? ObtenerUltimoRespaldo()
    {
        if (!Directory.Exists(Directorio))
        {
            return null;
        }

        return Directory.GetFiles(Directorio, "comedor-*.db")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private async Task VerificarIntegridadAsync(string ruta, CancellationToken ct)
    {
        await using var conexion = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = ruta,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ToString());
        await conexion.OpenAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "PRAGMA integrity_check;";
        var resultado = (string?)await comando.ExecuteScalarAsync(ct);
        if (!string.Equals(resultado, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"El respaldo no pasó la verificación de integridad de SQLite: {resultado}");
        }
    }

    private void AplicarRetencion()
    {
        var archivos = Directory.GetFiles(Directorio, "comedor-*.db")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var archivo in archivos.Skip(_opciones.Retencion))
        {
            try
            {
                File.Delete(archivo);
                LimpiarArchivosLado(archivo);
                _log.LogInformation("Respaldo antiguo eliminado por retención: {Ruta}.", archivo);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "No se pudo eliminar el respaldo antiguo {Ruta}.", archivo);
            }
        }
    }

    private static void LimpiarArchivosLado(string rutaBaseDatos)
    {
        foreach (var sufijo in new[] { "-wal", "-shm" })
        {
            var archivo = rutaBaseDatos + sufijo;
            try
            {
                if (File.Exists(archivo))
                {
                    File.Delete(archivo);
                }
            }
            catch
            {
                // Los sidecars vacíos no invalidan el respaldo.
            }
        }
    }
}
