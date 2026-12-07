using Comedor.Printing;
using Microsoft.Extensions.Configuration;

namespace Comedor.PrintSpike;

internal sealed record ConfiguracionCargada(PrintingOptions Opciones, IReadOnlyList<string> Archivos);

internal static class ConfiguracionImpresion
{
    public static ConfiguracionCargada Cargar()
    {
        // Se usa un solo archivo: el primero que exista en orden de prioridad.
        // Así la configuración publicada no se mezcla con la del repositorio.
        var archivo = RutasCandidatas()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(File.Exists);

        var archivos = archivo is null ? [] : new[] { archivo };
        var constructor = new ConfigurationBuilder();
        if (archivo is not null)
        {
            constructor.AddJsonFile(archivo, optional: true, reloadOnChange: false);
        }

        constructor.AddEnvironmentVariables();

        IConfigurationRoot configuracion;
        try
        {
            configuracion = constructor.Build();
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            throw new InvalidOperationException(
                $"No se pudo leer appsettings.json: {ex.Message}. Revise que el JSON sea válido.",
                ex);
        }

        var opciones = configuracion
            .GetSection(PrintingOptions.Seccion)
            .Get<PrintingOptions>() ?? new PrintingOptions();

        return new ConfiguracionCargada(opciones, archivos);
    }

    private static IEnumerable<string> RutasCandidatas()
    {
        var baseDir = AppContext.BaseDirectory;

        // Spike publicado junto a la API: ../api/appsettings.json
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "api", "appsettings.json"));

        // Ejecución desde el repositorio con 'dotnet run':
        // src/Comedor.PrintSpike/bin/<config>/net10.0 -> raíz del repositorio
        yield return Path.GetFullPath(
            Path.Combine(baseDir, "..", "..", "..", "..", "src", "Comedor.Api", "appsettings.json"));

        // Búsqueda desde el directorio actual hacia arriba (por si se ejecuta desde otra carpeta).
        var directorio = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directorio is not null)
        {
            yield return Path.Combine(directorio.FullName, "src", "Comedor.Api", "appsettings.json");
            directorio = directorio.Parent;
        }

        // Archivo local opcional junto al ejecutable del Spike.
        yield return Path.Combine(baseDir, "appsettings.json");
    }
}
