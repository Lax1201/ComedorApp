using Comedor.Api.Data;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class RecoveryTests
{
    [Fact]
    public async Task Reinicio_ConTrabajoEnviadoSinResultado_LoMarcaInciertoSinDuplicar()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "comedor-api-tests", Guid.NewGuid().ToString("N"));
        Guid trabajoId;
        Guid comandaId;

        var factory1 = new ComedorApiFactory(dataDir, eliminarAlFinal: false);
        using (var cliente1 = factory1.CreateClient())
        {
            var ahora = DateTime.UtcNow;
            using var scope = factory1.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();

            var comanda = new Comanda
            {
                FechaOperativa = "2026-12-07",
                NumeroDiario = 1,
                TipoPedido = TipoPedido.PARA_AQUI,
                NombreCliente = "Cliente recuperado",
                FechaCreacion = ahora,
                TotalCentavos = 1000,
                EstadoPago = EstadoPago.SIN_PAGAR,
                ClaveIdempotencia = Guid.NewGuid().ToString(),
                HuellaSolicitud = new string('a', 64),
            };

            var trabajo = new TrabajoImpresion
            {
                ComandaId = comanda.Id,
                NumeroIntento = 1,
                TipoImpresion = TipoImpresion.ORIGINAL,
                Estado = EstadoImpresion.ENVIADO,
                FechaCreacion = ahora,
                FechaEnvio = ahora,
                IdTransporte = "12345",
            };

            db.Comandas.Add(comanda);
            db.TrabajosImpresion.Add(trabajo);
            await db.SaveChangesAsync();

            comandaId = comanda.Id;
            trabajoId = trabajo.Id;
        }

        factory1.Dispose();

        using var factory2 = new ComedorApiFactory(dataDir);
        _ = factory2.CreateClient();

        TrabajoImpresion? recuperado = null;
        for (var i = 0; i < 100; i++)
        {
            using var scope = factory2.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            recuperado = await db.TrabajosImpresion
                .AsNoTracking()
                .SingleOrDefaultAsync(t => t.Id == trabajoId);

            if (recuperado?.Estado == EstadoImpresion.RESULTADO_INCIERTO)
            {
                break;
            }

            await Task.Delay(100);
        }

        Assert.NotNull(recuperado);
        Assert.Equal(EstadoImpresion.RESULTADO_INCIERTO, recuperado!.Estado);
        Assert.NotNull(recuperado.FechaResultado);
        Assert.Contains("reinició", recuperado.MensajeError!);

        using var scopeFinal = factory2.Services.CreateScope();
        var dbFinal = scopeFinal.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await dbFinal.Comandas.CountAsync(c => c.Id == comandaId));
        Assert.Equal(1, await dbFinal.TrabajosImpresion.CountAsync(t => t.ComandaId == comandaId));
    }
}
