using System.Text;
using Comedor.Printing;
using Comedor.Printing.Transports;

namespace Comedor.Printing.Tests;

public sealed class FileTransportTests
{
    [Fact]
    public async Task Submit_GeneraBinarioYVistaPrevia()
    {
        var directorio = CrearDirectorioTemporal();
        try
        {
            var opciones = TestOpciones.Crear();
            opciones.DumpDirectory = directorio;
            var transporte = new FileTransport(opciones);
            var datos = new EscPosBuilder(opciones)
                .Inicializar()
                .CodePage(19)
                .Linea("PRUEBA DE ARCHIVO áéíóúñÑ")
                .Construir();

            var resultado = await transporte.SubmitAsync(datos, "Prueba de archivo", CancellationToken.None);

            Assert.True(resultado.Exito);
            Assert.False(string.IsNullOrWhiteSpace(resultado.IdTransporte));

            var bin = Directory.GetFiles(directorio, "*.bin").Single();
            var txt = Directory.GetFiles(directorio, "*.txt").Single();

            Assert.Equal(datos, await File.ReadAllBytesAsync(bin));
            var vistaPrevia = await File.ReadAllTextAsync(txt, Encoding.UTF8);
            Assert.Contains("Vista previa de Comedor.Printing", vistaPrevia);
            Assert.Contains("Prueba de archivo", vistaPrevia);
            Assert.Contains("PRUEBA DE ARCHIVO áéíóúñÑ", vistaPrevia);
            Assert.Contains("ESC t 19", vistaPrevia);
        }
        finally
        {
            Directory.Delete(directorio, recursive: true);
        }
    }

    [Fact]
    public async Task EscenarioExito_ProgresaHastaCompleto()
    {
        var directorio = CrearDirectorioTemporal();
        try
        {
            var opciones = TestOpciones.Crear();
            opciones.DumpDirectory = directorio;
            var reloj = new RelojManual();
            var transporte = new FileTransport(opciones, EscenarioTransporteArchivo.Exito, reloj);
            var envio = await transporte.SubmitAsync([1, 2, 3], "Prueba", CancellationToken.None);

            var primero = await transporte.GetJobStatusAsync(envio.IdTransporte!, CancellationToken.None);
            Assert.True(primero.Existe);
            Assert.Equal(TransportJobPhase.EnCola, primero.Fase);

            reloj.Avanzar(TimeSpan.FromMilliseconds(300));
            var segundo = await transporte.GetJobStatusAsync(envio.IdTransporte!, CancellationToken.None);
            Assert.Equal(TransportJobPhase.Imprimiendo, segundo.Fase);

            reloj.Avanzar(TimeSpan.FromMilliseconds(500));
            var final = await transporte.GetJobStatusAsync(envio.IdTransporte!, CancellationToken.None);
            Assert.Equal(TransportJobPhase.Completo, final.Fase);
        }
        finally
        {
            Directory.Delete(directorio, recursive: true);
        }
    }

    [Fact]
    public async Task EscenarioDesapareceSinError_DejaDeExistir()
    {
        var directorio = CrearDirectorioTemporal();
        try
        {
            var opciones = TestOpciones.Crear();
            opciones.DumpDirectory = directorio;
            var reloj = new RelojManual();
            var transporte = new FileTransport(opciones, EscenarioTransporteArchivo.DesapareceSinError, reloj);
            var envio = await transporte.SubmitAsync([1], "Prueba", CancellationToken.None);

            reloj.Avanzar(TimeSpan.FromMilliseconds(500));
            var estado = await transporte.GetJobStatusAsync(envio.IdTransporte!, CancellationToken.None);

            Assert.False(estado.Existe);
        }
        finally
        {
            Directory.Delete(directorio, recursive: true);
        }
    }

    [Fact]
    public async Task EscenarioQuedaEnCola_NoPermiteCancelar()
    {
        var directorio = CrearDirectorioTemporal();
        try
        {
            var opciones = TestOpciones.Crear();
            opciones.DumpDirectory = directorio;
            var transporte = new FileTransport(opciones, EscenarioTransporteArchivo.QuedaEnCola);
            var envio = await transporte.SubmitAsync([1], "Prueba", CancellationToken.None);

            var cancelado = await transporte.TryCancelJobAsync(envio.IdTransporte!, CancellationToken.None);
            var estado = await transporte.GetJobStatusAsync(envio.IdTransporte!, CancellationToken.None);

            Assert.False(cancelado);
            Assert.True(estado.Existe);
            Assert.Equal(TransportJobPhase.EnCola, estado.Fase);
        }
        finally
        {
            Directory.Delete(directorio, recursive: true);
        }
    }

    private static string CrearDirectorioTemporal()
    {
        var ruta = Path.Combine(Path.GetTempPath(), "comedor-printing-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ruta);
        return ruta;
    }

    private sealed class RelojManual : TimeProvider
    {
        private DateTimeOffset _ahora = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;
    }
}
