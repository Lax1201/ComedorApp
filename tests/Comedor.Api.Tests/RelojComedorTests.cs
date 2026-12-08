using Comedor.Api.Configuracion;
using Comedor.Api.Services;

namespace Comedor.Api.Tests;

public sealed class RelojComedorTests
{
    [Fact]
    public void FechaOperativa_RespetaHoraDeCorte()
    {
        var opciones = new ComedorOptions { HoraCorteOperativo = "02:00" };
        var relojFijo = new RelojFijo(new DateTimeOffset(2026, 12, 8, 7, 30, 0, TimeSpan.Zero));
        var reloj = new RelojComedor(relojFijo, opciones);

        // 07:30 UTC = 01:30 en Managua; con corte a las 02:00 pertenece al día anterior.
        Assert.Equal("2026-12-07", reloj.FechaOperativaActual());

        relojFijo.Ahora = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero); // 03:00 local
        Assert.Equal("2026-12-08", reloj.FechaOperativaActual());
    }

    [Fact]
    public void ConversionALocal_UsaUtcMenosSeis()
    {
        var opciones = new ComedorOptions();
        var reloj = new RelojComedor(
            new RelojFijo(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)),
            opciones);

        var local = reloj.ConvertirALocal(new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc));

        Assert.Equal(new DateTime(2026, 12, 8, 6, 0, 0), local);
    }

    private sealed class RelojFijo : TimeProvider
    {
        public RelojFijo(DateTimeOffset ahora)
        {
            Ahora = ahora;
        }

        public DateTimeOffset Ahora { get; set; }

        public override DateTimeOffset GetUtcNow() => Ahora;
    }
}
