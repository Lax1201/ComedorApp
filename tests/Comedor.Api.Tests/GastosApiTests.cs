using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class GastosApiTests
{
    [Fact]
    public async Task Gastos_RegistrarIdempotenciaValidacionYConsulta()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();

        var clave = Guid.NewGuid().ToString();
        var crear = await PruebasHttp.PostJsonAsync(
            client,
            "/api/gastos",
            new { claveIdempotencia = clave, concepto = "  Hielo  ", montoCentavos = 1500L },
            clave);
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var gasto = await crear.Content.ReadFromJsonAsync<GastoDto>(PruebasHttp.Json);
        Assert.NotNull(gasto);
        Assert.NotEqual(Guid.Empty, gasto!.Id);
        Assert.Equal("Hielo", gasto.Concepto);
        Assert.Equal(1500, gasto.MontoCentavos);
        Assert.False(gasto.Anulado);
        Assert.Null(gasto.FechaAnulacion);
        Assert.Null(gasto.MotivoAnulacion);

        var repetida = await PruebasHttp.PostJsonAsync(
            client,
            "/api/gastos",
            new { claveIdempotencia = clave, concepto = "Hielo", montoCentavos = 1500L },
            clave);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        var repetido = await repetida.Content.ReadFromJsonAsync<GastoDto>(PruebasHttp.Json);
        Assert.Equal(gasto.Id, repetido!.Id);

        var conflicto = await PruebasHttp.PostJsonAsync(
            client,
            "/api/gastos",
            new { claveIdempotencia = clave, concepto = "Hielo", montoCentavos = 1600L },
            clave);
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);

        var sinClave = await client.PostAsJsonAsync(
            "/api/gastos",
            new { concepto = "Gas", montoCentavos = 500L },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.BadRequest, sinClave.StatusCode);

        var claveCuerpo = Guid.NewGuid().ToString();
        var porCuerpo = await client.PostAsJsonAsync(
            "/api/gastos",
            new { claveIdempotencia = claveCuerpo, concepto = "Gas", montoCentavos = 800L },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.Created, porCuerpo.StatusCode);
        var gas = await porCuerpo.Content.ReadFromJsonAsync<GastoDto>(PruebasHttp.Json);
        Assert.NotNull(gas);
        Assert.Equal("Gas", gas!.Concepto);

        foreach (var (concepto, monto) in new (string, long)[]
        {
            ("", 500),
            (new string('X', 151), 500),
            ("Válido", 0),
            ("Válido", -100),
        })
        {
            var invalido = await PruebasHttp.PostJsonAsync(
                client,
                "/api/gastos",
                new { claveIdempotencia = Guid.NewGuid().ToString(), concepto, montoCentavos = monto },
                Guid.NewGuid().ToString());
            Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        }

        var dia = await client.GetFromJsonAsync<GastosDiaDto>(
            $"/api/gastos?fecha={gasto.FechaOperativa}",
            PruebasHttp.Json);
        Assert.NotNull(dia);
        Assert.Equal(2300, dia!.TotalGastosCentavos);
        Assert.Equal(2, dia.Gastos.Count);
        Assert.Contains(dia.Gastos, g => g.Id == gasto.Id);
        Assert.Contains("Hielo", dia.ConceptosFrecuentes);
        Assert.Contains("Gas", dia.ConceptosFrecuentes);

        var hoy = await client.GetFromJsonAsync<GastosDiaDto>("/api/gastos", PruebasHttp.Json);
        Assert.Equal(gasto.FechaOperativa, hoy!.FechaOperativa);

        var otroDia = await client.GetFromJsonAsync<GastosDiaDto>(
            "/api/gastos?fecha=2020-01-01",
            PruebasHttp.Json);
        Assert.Equal(0, otroDia!.TotalGastosCentavos);
        Assert.Empty(otroDia.Gastos);

        var fechaInvalida = await client.GetAsync("/api/gastos?fecha=no-es-fecha");
        Assert.Equal(HttpStatusCode.BadRequest, fechaInvalida.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(2, await db.GastosMiscelaneos.CountAsync());
    }

    [Fact]
    public async Task Gastos_ConceptosRecientes_SeDistinctanYLimitanAOcho()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();

        for (var i = 1; i <= 9; i++)
        {
            var respuesta = await PruebasHttp.PostJsonAsync(
                client,
                "/api/gastos",
                new
                {
                    claveIdempotencia = Guid.NewGuid().ToString(),
                    concepto = $"Concepto {i}",
                    montoCentavos = 100L * i,
                },
                Guid.NewGuid().ToString());
            Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        }

        var repetido = await PruebasHttp.PostJsonAsync(
            client,
            "/api/gastos",
            new
            {
                claveIdempotencia = Guid.NewGuid().ToString(),
                concepto = "Concepto 9",
                montoCentavos = 999L,
            },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Created, repetido.StatusCode);

        var dia = await client.GetFromJsonAsync<GastosDiaDto>("/api/gastos", PruebasHttp.Json);
        Assert.Equal(8, dia!.ConceptosFrecuentes.Count);
        Assert.Equal(
            8,
            dia.ConceptosFrecuentes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(100 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8 + 9) + 999L, dia.TotalGastosCentavos);
    }

    [Fact]
    public async Task Gastos_AnularConPin_IdempotenteYReporteConNeto()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2);
        Assert.NotNull(comanda);

        var hielo = await CrearGastoAsync(client, "Hielo", 1500);
        var gas = await CrearGastoAsync(client, "Gas", 800);
        var verduras = await CrearGastoAsync(client, "Verduras", 300);

        var sinToken = await client.PostAsJsonAsync(
            $"/api/admin/gastos/{verduras.Id}/anular",
            new { motivo = "Sin sesión" },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);

        var token = await PruebasHttp.LoginAdminAsync(client);
        var anular = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            $"/api/admin/gastos/{verduras.Id}/anular",
            token,
            new { motivo = "Compra duplicada" }));
        Assert.Equal(HttpStatusCode.OK, anular.StatusCode);
        var anulada = await anular.Content.ReadFromJsonAsync<GastoDto>(PruebasHttp.Json);
        Assert.NotNull(anulada);
        Assert.True(anulada!.Anulado);
        Assert.NotNull(anulada.FechaAnulacion);
        Assert.Equal("Compra duplicada", anulada.MotivoAnulacion);

        var repetida = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            $"/api/admin/gastos/{verduras.Id}/anular",
            token));
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        var repetidaDto = await repetida.Content.ReadFromJsonAsync<GastoDto>(PruebasHttp.Json);
        Assert.Equal(anulada.FechaAnulacion, repetidaDto!.FechaAnulacion);
        Assert.Equal("Compra duplicada", repetidaDto.MotivoAnulacion);

        var inexistente = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            $"/api/admin/gastos/{Guid.NewGuid()}/anular",
            token,
            new { motivo = "No existe" }));
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        var fecha = comanda!.FechaOperativa;
        var dia = await client.GetFromJsonAsync<GastosDiaDto>(
            $"/api/gastos?fecha={fecha}",
            PruebasHttp.Json);
        Assert.NotNull(dia);
        Assert.Equal(2300, dia!.TotalGastosCentavos);
        Assert.Equal(3, dia.Gastos.Count);
        Assert.Contains(dia.Gastos, g => g.Id == hielo.Id && !g.Anulado);
        Assert.Contains(dia.Gastos, g => g.Id == gas.Id && !g.Anulado);
        Assert.Contains(dia.Gastos, g => g.Id == verduras.Id && g.Anulado && g.FechaAnulacion is not null);
        Assert.DoesNotContain("Verduras", dia.ConceptosFrecuentes);

        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={fecha}",
            PruebasHttp.Json);
        Assert.NotNull(reporte);
        Assert.Equal(1, reporte!.CantidadOrdenes);
        Assert.Equal(2000, reporte.TotalCentavos);
        Assert.Equal(2300, reporte.TotalGastosCentavos);
        Assert.Equal(-300, reporte.NetoCentavos);
        Assert.NotNull(reporte.Gastos);
        var gastosReporte = reporte.Gastos!;
        Assert.Equal(2, gastosReporte.Count);
        Assert.Contains(gastosReporte, g => g.Concepto == "Hielo" && g.MontoCentavos == 1500);
        Assert.Contains(gastosReporte, g => g.Concepto == "Gas" && g.MontoCentavos == 800);
        Assert.DoesNotContain(gastosReporte, g => g.Concepto == "Verduras");
        Assert.Equal(reporte.TotalCentavos, reporte.Productos.Sum(l => l.SubtotalCentavos));

        var imprimir = await client.PostAsync(
            $"/api/reportes/ventas-diarias/imprimir?fecha={fecha}",
            null);
        Assert.Equal(HttpStatusCode.Accepted, imprimir.StatusCode);
        var solicitud = await imprimir.Content.ReadFromJsonAsync<ReporteImpresionRespuesta>(PruebasHttp.Json);
        Assert.NotNull(solicitud);
        var trabajo = await EsperarTrabajoAsync(factory, solicitud!.IdTrabajo);
        Assert.Equal(EstadoImpresion.VERIFICADO, trabajo.Estado);

        var dumps = Path.Combine(factory.DataDirectory, "dumps");
        var vista = Directory.GetFiles(dumps, "*.txt")
            .Select(File.ReadAllText)
            .Single(texto => texto.Contains("REPORTE DE VENTAS", StringComparison.Ordinal));
        Assert.Contains("TOTAL GENERAL", vista);
        Assert.Contains("C$ 20.00", vista);
        Assert.Contains("GASTOS DEL DÍA", vista);
        Assert.Contains("Hielo", vista);
        Assert.Contains("C$ 15.00", vista);
        Assert.Contains("Gas", vista);
        Assert.Contains("C$ 8.00", vista);
        Assert.DoesNotContain("Verduras", vista);
        Assert.Contains("TOTAL GASTOS", vista);
        Assert.Contains("C$ 23.00", vista);
        Assert.Contains("NETO (VENTAS - GASTOS)", vista);
        Assert.Contains("C$ -3.00", vista);
        Assert.True(
            vista.IndexOf("TOTAL GENERAL", StringComparison.Ordinal)
            < vista.IndexOf("GASTOS DEL DÍA", StringComparison.Ordinal));
        Assert.True(
            vista.IndexOf("GASTOS DEL DÍA", StringComparison.Ordinal)
            < vista.IndexOf("TOTAL GASTOS", StringComparison.Ordinal));
        Assert.True(
            vista.IndexOf("TOTAL GASTOS", StringComparison.Ordinal)
            < vista.IndexOf("NETO (VENTAS - GASTOS)", StringComparison.Ordinal));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(3, await db.GastosMiscelaneos.CountAsync());
        Assert.Equal(1, await db.Comandas.CountAsync());
    }

    private static async Task<GastoDto> CrearGastoAsync(
        HttpClient client,
        string concepto,
        long montoCentavos)
    {
        var clave = Guid.NewGuid().ToString();
        var respuesta = await PruebasHttp.PostJsonAsync(
            client,
            "/api/gastos",
            new { claveIdempotencia = clave, concepto, montoCentavos },
            clave);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var gasto = await respuesta.Content.ReadFromJsonAsync<GastoDto>(PruebasHttp.Json);
        Assert.NotNull(gasto);
        return gasto!;
    }

    private static async Task<TrabajoImpresion> EsperarTrabajoAsync(
        ComedorApiFactory factory,
        Guid trabajoId)
    {
        for (var intento = 0; intento < 200; intento++)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            var trabajo = await db.TrabajosImpresion
                .AsNoTracking()
                .SingleAsync(t => t.Id == trabajoId);
            if (trabajo.Estado is EstadoImpresion.VERIFICADO or EstadoImpresion.ERROR or EstadoImpresion.RESULTADO_INCIERTO)
            {
                return trabajo;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"El trabajo de impresión {trabajoId} no terminó a tiempo.");
    }
}
