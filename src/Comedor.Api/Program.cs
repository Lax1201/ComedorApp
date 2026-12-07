using System.Text.Json;
using Comedor.Api.Endpoints;
using Comedor.Api.Services;
using Comedor.Printing;
using Comedor.Printing.Transports;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Hosting.WindowsServices;

// La API debe leer appsettings.json desde su carpeta publicada, no desde el directorio
// de trabajo (los servicios de Windows arrancan en System32).
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Host.UseWindowsService(options => options.ServiceName = "ComedorApi");

var opcionesImpresion = builder.Configuration
    .GetSection(PrintingOptions.Seccion)
    .Get<PrintingOptions>() ?? new PrintingOptions();

try
{
    opcionesImpresion.Validar();
}
catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
{
    throw new InvalidOperationException($"Configuración Printing inválida: {ex.Message}", ex);
}

builder.Services.AddSingleton(opcionesImpresion);
builder.Services.AddSingleton(new TicketRenderer(opcionesImpresion));
builder.Services.AddSingleton<IPrinterTransport>(sp =>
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
});
builder.Services.AddSingleton(sp => PrintJobMonitor.DesdeOpciones(
    sp.GetRequiredService<IPrinterTransport>(),
    sp.GetRequiredService<PrintingOptions>()));
builder.Services.AddSingleton<PrintTestService>();

builder.Services.ConfigureHttpJsonOptions(opciones =>
{
    opciones.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});
builder.Services.AddProblemDetails();

var app = builder.Build();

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

app.MapSalud();
app.MapImpresionEndpoints(opcionesImpresion, opcionesImpresion.EnableTestEndpoints);

app.Run();

static IPrinterTransport CrearTransporteWindows(PrintingOptions opciones)
{
    if (!OperatingSystem.IsWindows())
    {
        throw new PlatformNotSupportedException(
            "El transporte WindowsSpooler requiere Windows. Use Printing:Transport = \"File\" para desarrollo.");
    }

    return new WindowsSpoolerTransport(opciones.PrinterName);
}
