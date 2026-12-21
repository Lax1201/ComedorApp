using System.Globalization;
using System.Text.Json;
using Comedor.Api.Configuracion;
using Comedor.Api.Data;
using Comedor.Api.Endpoints;
using Comedor.Api.Middleware;
using Comedor.Api.Services;
using Comedor.Printing;
using Comedor.Printing.Transports;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

// Configuración de runtime (HTTPS, PIN inicial) fuera del repositorio y de la carpeta publicada.
// No se carga en Testing para que las pruebas no dependan de C:\ProgramData.
var opcionesIniciales = builder.Configuration
    .GetSection(ComedorOptions.Seccion)
    .Get<ComedorOptions>() ?? new ComedorOptions();

if (!builder.Environment.IsEnvironment("Testing")
    && opcionesIniciales.CargarConfiguracionRuntime)
{
    var directorioConfig = Path.GetFullPath(opcionesIniciales.ObtenerDirectorioConfig());
    if (Directory.Exists(directorioConfig))
    {
        foreach (var archivo in Directory
                     .GetFiles(directorioConfig, "*.json")
                     .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            builder.Configuration.AddJsonFile(archivo, optional: true, reloadOnChange: false);
        }

        // Las variables de entorno siguen teniendo prioridad sobre los archivos de runtime.
        builder.Configuration.AddEnvironmentVariables();
    }
}

var opcionesHttps = builder.Configuration
    .GetSection(HttpsOptions.Seccion)
    .Get<HttpsOptions>() ?? new HttpsOptions();

if (opcionesHttps.Enabled)
{
    opcionesHttps.Validar();
    builder.WebHost.ConfigureKestrel(kestrel =>
    {
        kestrel.AddServerHeader = false;
        kestrel.ListenLocalhost(opcionesHttps.HttpLocalPort);
        kestrel.ListenAnyIP(opcionesHttps.Port, listen =>
            listen.UseHttps(opcionesHttps.PfxPath, opcionesHttps.PfxPassword));
    });
}

builder.Host.UseWindowsService(opciones => opciones.ServiceName = "ComedorApi");

builder.Host.UseSerilog((contexto, _, configuracionLogger) =>
{
    var opciones = contexto.Configuration
        .GetSection(ComedorOptions.Seccion)
        .Get<ComedorOptions>() ?? new ComedorOptions();

    configuracionLogger
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture);

    try
    {
        var rutas = new RutasComedor(opciones);
        rutas.CrearDirectorios();
        configuracionLogger.WriteTo.File(
            Path.Combine(rutas.DirectorioLogs, "comedor-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            shared: true,
            formatProvider: CultureInfo.InvariantCulture);
    }
    catch
    {
        // Si no se puede escribir el log en disco, la consola sigue funcionando.
    }
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp =>
{
    var opciones = sp.GetRequiredService<IConfiguration>()
        .GetSection(ComedorOptions.Seccion)
        .Get<ComedorOptions>() ?? new ComedorOptions();
    opciones.Validar();
    return opciones;
});
builder.Services.AddSingleton(sp =>
{
    var opciones = sp.GetRequiredService<IConfiguration>()
        .GetSection(AdminOptions.Seccion)
        .Get<AdminOptions>() ?? new AdminOptions();
    opciones.Validar();
    return opciones;
});
builder.Services.AddSingleton(sp =>
{
    var opciones = sp.GetRequiredService<IConfiguration>()
        .GetSection(BackupsOptions.Seccion)
        .Get<BackupsOptions>() ?? new BackupsOptions();
    opciones.Validar();
    return opciones;
});
builder.Services.AddSingleton(sp =>
{
    var opciones = sp.GetRequiredService<IConfiguration>()
        .GetSection(PrintingOptions.Seccion)
        .Get<PrintingOptions>() ?? new PrintingOptions();
    opciones.Validar();
    return opciones;
});
builder.Services.AddSingleton(sp => new RutasComedor(sp.GetRequiredService<ComedorOptions>()));
builder.Services.AddSingleton<RelojComedor>();
builder.Services.AddSingleton<InicioServidor>();
builder.Services.AddSingleton<SqlitePragmaInterceptor>();

builder.Services.AddDbContext<ComedorDbContext>((sp, opciones) =>
{
    var rutas = sp.GetRequiredService<RutasComedor>();
    rutas.CrearDirectorios();
    opciones.UseSqlite(SqliteConnectionStringFactory.Crear(rutas.RutaBaseDatos));
    opciones.AddInterceptors(sp.GetRequiredService<SqlitePragmaInterceptor>());
    if (sp.GetRequiredService<IHostEnvironment>().IsDevelopment())
    {
        opciones.EnableSensitiveDataLogging();
    }
});

builder.Services.AddSingleton<TicketRenderer>(sp =>
    new TicketRenderer(sp.GetRequiredService<PrintingOptions>()));
builder.Services.AddSingleton<IPrinterTransport>(CrearTransporte);
builder.Services.AddSingleton(sp => PrintJobMonitor.DesdeOpciones(
    sp.GetRequiredService<IPrinterTransport>(),
    sp.GetRequiredService<PrintingOptions>()));
builder.Services.AddSingleton<PrintSubmissionGate>();
builder.Services.AddSingleton<PrintQueueSignal>();
builder.Services.AddSingleton<PrintTestService>();
builder.Services.AddScoped<ComandaService>();
builder.Services.AddScoped<CreditosService>();
builder.Services.AddScoped<GastosService>();
builder.Services.AddScoped<ProductosImagenService>();
builder.Services.AddScoped<ReporteService>();
builder.Services.AddScoped<PrintJobProcessor>();
builder.Services.AddScoped<TicketPreviewService>();
builder.Services.AddScoped<PrintRecoveryService>();
builder.Services.AddScoped<InicializadorBaseDatos>();
builder.Services.AddHostedService<PrintQueueService>();

builder.Services.AddSingleton<AdminSessionStore>();
builder.Services.AddScoped<AdminAuthService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddHostedService<BackupBackgroundService>();

builder.Services.ConfigureHttpJsonOptions(opciones =>
{
    opciones.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseSerilogRequestLogging();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var caracteristica = context.Features.Get<IExceptionHandlerFeature>();
        app.Logger.LogError(caracteristica?.Error, "Error no controlado en la API.");

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await Results.Problem(
                title: "Error interno del servidor",
                detail: "Ocurrió un error inesperado. Revise los registros de la API.",
                statusCode: StatusCodes.Status500InternalServerError)
            .ExecuteAsync(context);
    });
});

using (var scope = app.Services.CreateScope())
{
    var inicializador = scope.ServiceProvider.GetRequiredService<InicializadorBaseDatos>();
    await inicializador.InicializarAsync(CancellationToken.None);
}

if (opcionesHttps.Enabled)
{
    app.Logger.LogInformation(
        "HTTPS habilitado en el puerto {Puerto}; HTTP local de diagnóstico en {HttpLocalPort}.",
        opcionesHttps.Port,
        opcionesHttps.HttpLocalPort);
}

var rutaIndex = Path.Combine(
    app.Environment.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot"),
    "index.html");
var hayPwa = File.Exists(rutaIndex);

if (hayPwa)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseMiddleware<AdminAuthMiddleware>();

app.MapSalud();
app.MapCatalogoEndpoints();
app.MapComandasEndpoints();
app.MapCreditosEndpoints();
app.MapGastosEndpoints();
app.MapReportesEndpoints();
app.MapImpresionEndpoints(app.Configuration.GetValue<bool>("Printing:EnableTestEndpoints"));
app.MapAdminEndpoints();
app.MapMediaEndpoints();

app.Map(
    "/api/{**resto}",
    () => Results.Problem(
        title: "Recurso no encontrado",
        detail: "La ruta de la API no existe.",
        statusCode: 404));

if (hayPwa)
{
    app.MapFallbackToFile("index.html");
}

app.Run();

static IPrinterTransport CrearTransporte(IServiceProvider sp)
{
    var opciones = sp.GetRequiredService<PrintingOptions>();
    return opciones.Transport.Trim().ToLowerInvariant() switch
    {
        "windowsspooler" => CrearTransporteWindows(opciones),
        "file" => new FileTransport(opciones),
        "fake" => new FakeTransport(),
        _ => throw new InvalidOperationException(
            $"Printing:Transport '{opciones.Transport}' no es válido. Use WindowsSpooler, File o Fake."),
    };
}

static IPrinterTransport CrearTransporteWindows(PrintingOptions opciones)
{
    if (!OperatingSystem.IsWindows())
    {
        throw new PlatformNotSupportedException(
            "El transporte WindowsSpooler requiere Windows. Use Printing:Transport = \"File\" para desarrollo.");
    }

    return new WindowsSpoolerTransport(opciones.PrinterName);
}

public partial class Program;
