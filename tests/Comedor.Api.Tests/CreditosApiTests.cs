using System.Net;
using System.Net.Http.Json;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Comedor.Api.Tests;

public sealed class CreditosApiTests
{
    [Fact]
    public async Task AdminCreditos_CRUDConPinYListaPublicaFiltrada()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();

        var sinToken = await client.GetAsync("/api/admin/creditos/clientes");
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);

        var token = await PruebasHttp.LoginAdminAsync(client);
        var crear = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/creditos/clientes",
            token,
            new { nombre = "María López", nota = "Cuenta familiar", activo = true }));
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var creada = await crear.Content.ReadFromJsonAsync<ClienteCreditoDto>(PruebasHttp.Json);
        Assert.NotNull(creada);
        Assert.Equal("María López", creada!.Nombre);
        Assert.True(creada.Activo);
        Assert.Equal(0, creada.SaldoPendienteCentavos);

        var duplicado = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/creditos/clientes",
            token,
            new { nombre = "maría lópez", activo = true }));
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);

        var invalido = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/creditos/clientes",
            token,
            new { nombre = "", activo = true }));
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);

        var actualizar = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Put,
            $"/api/admin/creditos/clientes/{creada.Id}",
            token,
            new { nombre = "María López", nota = "Cuenta desactivada", activo = false }));
        Assert.Equal(HttpStatusCode.OK, actualizar.StatusCode);
        var actualizada = await actualizar.Content.ReadFromJsonAsync<ClienteCreditoDto>(PruebasHttp.Json);
        Assert.False(actualizada!.Activo);
        Assert.Equal("Cuenta desactivada", actualizada.Nota);

        var activos = await client.GetFromJsonAsync<ClienteCreditoDto[]>("/api/creditos/clientes?activos=true", PruebasHttp.Json);
        Assert.Empty(activos!);
        var todos = await client.GetFromJsonAsync<ClienteCreditoDto[]>("/api/creditos/clientes", PruebasHttp.Json);
        Assert.Single(todos!);
        Assert.False(todos![0].Activo);
    }

    [Fact]
    public async Task ComandaCredito_UsaNombreOficialYRechazaClienteInactivoOInexistente()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Carlos Crédito");

        var (respuesta, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            nombre: "Nombre libre",
            clienteCreditoId: cliente.Id);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.NotNull(comanda);
        Assert.Equal("Carlos Crédito", comanda!.NombreCliente);
        Assert.Equal("A_CREDITO", comanda.EstadoPago);
        Assert.Equal(cliente.Id, comanda.ClienteCreditoId);
        Assert.Equal(2000, comanda.TotalCentavos);

        var detalleCuenta = await client.GetFromJsonAsync<ClienteCreditoDetalleDto>(
            $"/api/creditos/clientes/{cliente.Id}",
            PruebasHttp.Json);
        Assert.Equal(2000, detalleCuenta!.Cliente.SaldoPendienteCentavos);
        Assert.Equal(1, detalleCuenta.Cliente.OrdenesPendientes);
        var comandaCuenta = Assert.Single(detalleCuenta.Comandas);
        Assert.Equal(comanda.Id, comandaCuenta.Id);
        Assert.Equal("A_CREDITO", comandaCuenta.EstadoPago);

        await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Put,
            $"/api/admin/creditos/clientes/{cliente.Id}",
            token,
            new { nombre = "Carlos Crédito", activo = false }));

        var (inactivo, _) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            clienteCreditoId: cliente.Id);
        Assert.Equal(HttpStatusCode.BadRequest, inactivo.StatusCode);

        var (inexistente, _) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            clienteCreditoId: 99999);
        Assert.Equal(HttpStatusCode.BadRequest, inexistente.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await db.Comandas.CountAsync());
    }

    [Fact]
    public async Task PasarComandaACredito_ActualizaEstadoCuentaYRechazaEstadosInvalidos()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Ana Crédito");

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 1);
        Assert.NotNull(comanda);
        Assert.Equal("SIN_PAGAR", comanda!.EstadoPago);

        var pasar = await client.PutAsJsonAsync(
            $"/api/comandas/{comanda.Id}/credito",
            new { clienteCreditoId = cliente.Id },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.OK, pasar.StatusCode);
        var actualizada = await pasar.Content.ReadFromJsonAsync<ComandaDetalleDto>(PruebasHttp.Json);
        Assert.NotNull(actualizada);
        Assert.Equal("A_CREDITO", actualizada!.Resumen.EstadoPago);
        Assert.Equal(cliente.Id, actualizada.Resumen.ClienteCreditoId);
        Assert.Equal("Ana Crédito", actualizada.Resumen.NombreCliente);
        Assert.Null(actualizada.Resumen.FechaPago);

        var cuenta = await client.GetFromJsonAsync<ClienteCreditoDetalleDto>(
            $"/api/creditos/clientes/{cliente.Id}",
            PruebasHttp.Json);
        Assert.Equal(1000, cuenta!.Cliente.SaldoPendienteCentavos);
        Assert.Equal(1, cuenta.Cliente.OrdenesPendientes);
        Assert.Equal("A_CREDITO", Assert.Single(cuenta.Comandas).EstadoPago);

        var filtroCredito = await client.GetFromJsonAsync<ListaComandasDto>(
            $"/api/comandas?fecha={comanda.FechaOperativa}&estadoPago=A_CREDITO",
            PruebasHttp.Json);
        Assert.Contains(filtroCredito!.Items, c => c.Id == comanda.Id);

        var filtroSinPagar = await client.GetFromJsonAsync<ListaComandasDto>(
            $"/api/comandas?fecha={comanda.FechaOperativa}&estadoPago=SIN_PAGAR",
            PruebasHttp.Json);
        Assert.DoesNotContain(filtroSinPagar!.Items, c => c.Id == comanda.Id);

        var repetida = await client.PutAsJsonAsync(
            $"/api/comandas/{comanda.Id}/credito",
            new { clienteCreditoId = cliente.Id },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);

        var (_, pagada) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString());
        await client.PutAsync($"/api/comandas/{pagada!.Id}/pago", null);
        var pasarPagada = await client.PutAsJsonAsync(
            $"/api/comandas/{pagada.Id}/credito",
            new { clienteCreditoId = cliente.Id },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.Conflict, pasarPagada.StatusCode);

        await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Put,
            $"/api/admin/creditos/clientes/{cliente.Id}",
            token,
            new { nombre = "Ana Crédito", activo = false }));

        var (_, otra) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString());
        var clienteInactivo = await client.PutAsJsonAsync(
            $"/api/comandas/{otra!.Id}/credito",
            new { clienteCreditoId = cliente.Id },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.BadRequest, clienteInactivo.StatusCode);
    }

    [Fact]
    public async Task AdicionAComandaCredito_SumaAlSaldoYNoDuplicaEmpaque()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Luis Crédito");

        var (_, comanda) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 1,
            tipo: "PARA_LLEVAR",
            clienteCreditoId: cliente.Id);
        Assert.NotNull(comanda);
        Assert.Equal("A_CREDITO", comanda!.EstadoPago);
        Assert.Equal(1500, comanda.TotalCentavos);

        var (respuestaAdicion, adicion) = await PruebasHttp.CrearAdicionAsync(
            client,
            comanda.Id,
            Guid.NewGuid().ToString(),
            catalogo.ProductoB,
            cantidad: 1);
        Assert.Equal(HttpStatusCode.Created, respuestaAdicion.StatusCode);
        Assert.NotNull(adicion);
        Assert.Equal("A_CREDITO", adicion!.Comanda.EstadoPago);
        Assert.Equal(4000, adicion.Comanda.TotalCentavos);
        Assert.Equal(500, adicion.Comanda.CargoEmpaqueCentavos);

        var cuenta = await client.GetFromJsonAsync<ClienteCreditoDetalleDto>(
            $"/api/creditos/clientes/{cliente.Id}",
            PruebasHttp.Json);
        Assert.Equal(4000, cuenta!.Cliente.SaldoPendienteCentavos);
        Assert.Equal(1, cuenta.Cliente.OrdenesPendientes);
        Assert.Equal("A_CREDITO", Assert.Single(cuenta.Comandas).EstadoPago);
    }

    [Fact]
    public async Task Abonos_IdempotenciaSaldoYRecalculoFifo()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Rosa Crédito");

        var (_, c1) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            clienteCreditoId: cliente.Id);
        var (_, c2) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoB,
            Guid.NewGuid().ToString(),
            clienteCreditoId: cliente.Id);
        Assert.NotNull(c1);
        Assert.NotNull(c2);

        var clave1 = Guid.NewGuid().ToString();
        var (primera, abono1) = await CrearAbonoAsync(client, cliente.Id, 1200, "Primer abono", clave1);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.NotNull(abono1);
        Assert.False(abono1!.Reutilizada);
        Assert.Equal(2300, abono1.Cliente.Cliente.SaldoPendienteCentavos);
        Assert.Equal(1, abono1.Cliente.Cliente.OrdenesPendientes);

        var detalleC1 = await client.GetFromJsonAsync<ComandaDetalleDto>($"/api/comandas/{c1!.Id}", PruebasHttp.Json);
        var detalleC2 = await client.GetFromJsonAsync<ComandaDetalleDto>($"/api/comandas/{c2!.Id}", PruebasHttp.Json);
        Assert.Equal("PAGADA", detalleC1!.Resumen.EstadoPago);
        Assert.NotNull(detalleC1.Resumen.FechaPago);
        Assert.Equal(abono1.Abono.FechaCreacion, detalleC1.Resumen.FechaPago);
        Assert.Equal("A_CREDITO", detalleC2!.Resumen.EstadoPago);
        Assert.Null(detalleC2.Resumen.FechaPago);

        var (repetida, reutilizada) = await CrearAbonoAsync(client, cliente.Id, 1200, "Primer abono", clave1);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.NotNull(reutilizada);
        Assert.True(reutilizada!.Reutilizada);
        Assert.Equal(abono1.Abono.Id, reutilizada.Abono.Id);
        Assert.Equal(2300, reutilizada.Cliente.Cliente.SaldoPendienteCentavos);

        var (conflicto, _) = await CrearAbonoAsync(client, cliente.Id, 100, "Otro", clave1);
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);

        var (excede, _) = await CrearAbonoAsync(client, cliente.Id, 2301, "Excede", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, excede.StatusCode);

        var (cero, _) = await CrearAbonoAsync(client, cliente.Id, 0, "Cero", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, cero.StatusCode);

        var clave2 = Guid.NewGuid().ToString();
        var (segunda, abono2) = await CrearAbonoAsync(client, cliente.Id, 2300, "Liquidación", clave2);
        Assert.Equal(HttpStatusCode.Created, segunda.StatusCode);
        Assert.NotNull(abono2);
        Assert.Equal(0, abono2!.Cliente.Cliente.SaldoPendienteCentavos);
        Assert.Equal(0, abono2.Cliente.Cliente.OrdenesPendientes);

        detalleC1 = await client.GetFromJsonAsync<ComandaDetalleDto>($"/api/comandas/{c1.Id}", PruebasHttp.Json);
        detalleC2 = await client.GetFromJsonAsync<ComandaDetalleDto>($"/api/comandas/{c2.Id}", PruebasHttp.Json);
        Assert.Equal("PAGADA", detalleC2!.Resumen.EstadoPago);
        Assert.Equal(abono2.Abono.FechaCreacion, detalleC2.Resumen.FechaPago);
        Assert.Equal(abono1.Abono.FechaCreacion, detalleC1!.Resumen.FechaPago);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(2, await db.AbonosCredito.CountAsync(a => a.ClienteCreditoId == cliente.Id));
    }

    [Fact]
    public async Task AnularAbono_ConPinRevierteFifoYNoBorraElAbono()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Pedro Crédito");

        var (_, c1) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            clienteCreditoId: cliente.Id);
        var (_, c2) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoB,
            Guid.NewGuid().ToString(),
            clienteCreditoId: cliente.Id);
        Assert.NotNull(c1);
        Assert.NotNull(c2);

        var (_, abono) = await CrearAbonoAsync(
            client,
            cliente.Id,
            3500,
            "Pago total",
            Guid.NewGuid().ToString());
        Assert.NotNull(abono);
        Assert.Equal(0, abono!.Cliente.Cliente.SaldoPendienteCentavos);

        var sinToken = await client.PostAsJsonAsync(
            $"/api/admin/creditos/abonos/{abono.Abono.Id}/anular",
            new { motivo = "Sin sesión" },
            PruebasHttp.Json);
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);

        var anular = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            $"/api/admin/creditos/abonos/{abono.Abono.Id}/anular",
            token,
            new { motivo = "Abono duplicado" }));
        Assert.Equal(HttpStatusCode.OK, anular.StatusCode);
        var anulada = await anular.Content.ReadFromJsonAsync<AbonoCreditoRespuesta>(PruebasHttp.Json);
        Assert.NotNull(anulada);
        Assert.True(anulada!.Abono.Anulado);
        Assert.NotNull(anulada.Abono.FechaAnulacion);
        Assert.Equal("Abono duplicado", anulada.Abono.MotivoAnulacion);
        Assert.Equal(3500, anulada.Cliente.Cliente.SaldoPendienteCentavos);
        Assert.Equal(2, anulada.Cliente.Cliente.OrdenesPendientes);
        Assert.All(anulada.Cliente.Comandas, c => Assert.Equal("A_CREDITO", c.EstadoPago));
        Assert.All(anulada.Cliente.Comandas, c => Assert.Null(c.FechaPago));

        var detalleC1 = await client.GetFromJsonAsync<ComandaDetalleDto>($"/api/comandas/{c1!.Id}", PruebasHttp.Json);
        var detalleC2 = await client.GetFromJsonAsync<ComandaDetalleDto>($"/api/comandas/{c2!.Id}", PruebasHttp.Json);
        Assert.Equal("A_CREDITO", detalleC1!.Resumen.EstadoPago);
        Assert.Equal("A_CREDITO", detalleC2!.Resumen.EstadoPago);
        Assert.Null(detalleC1.Resumen.FechaPago);
        Assert.Null(detalleC2.Resumen.FechaPago);

        var cuenta = await client.GetFromJsonAsync<ClienteCreditoDetalleDto>(
            $"/api/creditos/clientes/{cliente.Id}",
            PruebasHttp.Json);
        Assert.Single(cuenta!.Abonos);
        Assert.True(cuenta.Abonos[0].Anulado);
        Assert.Equal(0, cuenta.TotalAbonosVigentesCentavos);
        Assert.Equal(3500, cuenta.TotalCargosCentavos);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
        Assert.Equal(1, await db.AbonosCredito.CountAsync(a => a.ClienteCreditoId == cliente.Id));
    }

    [Fact]
    public async Task ReporteDiario_IncluyeCreditoGeneradoYAbonosVigentes()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Caja Crédito");

        var (_, credito) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 2,
            clienteCreditoId: cliente.Id);
        var (_, contado) = await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoB,
            Guid.NewGuid().ToString(),
            cantidad: 1);
        Assert.NotNull(credito);
        Assert.NotNull(contado);

        var (_, abono) = await CrearAbonoAsync(
            client,
            cliente.Id,
            1500,
            "Abono parcial",
            Guid.NewGuid().ToString());
        Assert.NotNull(abono);

        var fecha = credito!.FechaOperativa;
        var reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={fecha}",
            PruebasHttp.Json);
        Assert.NotNull(reporte);
        Assert.Equal(4500, reporte!.TotalCentavos);
        Assert.Equal(2000, reporte.TotalCreditoGeneradoCentavos);
        Assert.Equal(1500, reporte.TotalAbonosCreditoCentavos);
        Assert.Equal(
            reporte.TotalCentavos,
            reporte.Productos.Sum(l => l.SubtotalCentavos));

        var anular = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            $"/api/admin/creditos/abonos/{abono!.Abono.Id}/anular",
            token,
            new { motivo = "Prueba" }));
        Assert.Equal(HttpStatusCode.OK, anular.StatusCode);

        reporte = await client.GetFromJsonAsync<ReporteDiarioDto>(
            $"/api/reportes/ventas-diarias?fecha={fecha}",
            PruebasHttp.Json);
        Assert.Equal(2000, reporte!.TotalCreditoGeneradoCentavos);
        Assert.Equal(0, reporte.TotalAbonosCreditoCentavos);
    }

    [Fact]
    public async Task ComprobanteCredito_SeEncolaSoloManualmenteYSeImprime()
    {
        using var factory = new ComedorApiFactory();
        using var client = factory.CreateClient();
        var catalogo = await factory.SembrarCatalogoAsync();
        var token = await PruebasHttp.LoginAdminAsync(client);
        var cliente = await CrearClienteCreditoAsync(client, token, "Cliente Comprobante");

        await PruebasHttp.CrearComandaAsync(
            client,
            catalogo.ProductoA,
            Guid.NewGuid().ToString(),
            cantidad: 1,
            clienteCreditoId: cliente.Id);
        var (_, abono) = await CrearAbonoAsync(
            client,
            cliente.Id,
            400,
            "Abono inicial",
            Guid.NewGuid().ToString());
        Assert.NotNull(abono);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComedorDbContext>();
            Assert.Equal(0, await db.TrabajosImpresion.CountAsync(t => t.TipoImpresion == TipoImpresion.COMPROBANTE_CREDITO));
        }

        var imprimir = await client.PostAsync($"/api/creditos/clientes/{cliente.Id}/imprimir", null);
        Assert.Equal(HttpStatusCode.Accepted, imprimir.StatusCode);
        var comprobante = await imprimir.Content.ReadFromJsonAsync<ComprobanteCreditoRespuesta>(PruebasHttp.Json);
        Assert.NotNull(comprobante);
        Assert.Equal(cliente.Id, comprobante!.ClienteCreditoId);

        var trabajo = await EsperarTrabajoAsync(factory, comprobante.IdTrabajo);
        Assert.Equal(EstadoImpresion.VERIFICADO, trabajo.Estado);

        var dumps = Path.Combine(factory.DataDirectory, "dumps");
        var vista = Directory.GetFiles(dumps, "*.txt")
            .Select(File.ReadAllText)
            .Single(texto => texto.Contains("COMPROBANTE DE CRÉDITO", StringComparison.Ordinal));

        Assert.Contains("Cliente: Cliente Comprobante", vista);
        Assert.Contains("Último abono: C$ 4.00", vista);
        Assert.Contains("Abono inicial", vista);
        Assert.Contains("SALDO PENDIENTE", vista);
        Assert.Contains("C$ 6.00", vista);
        Assert.Contains("FIN DEL COMPROBANTE", vista);
    }

    private static async Task<ClienteCreditoDto> CrearClienteCreditoAsync(
        HttpClient client,
        string token,
        string nombre,
        bool activo = true)
    {
        var respuesta = await client.SendAsync(PruebasHttp.ConToken(
            HttpMethod.Post,
            "/api/admin/creditos/clientes",
            token,
            new { nombre, nota = "Prueba", activo }));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cliente = await respuesta.Content.ReadFromJsonAsync<ClienteCreditoDto>(PruebasHttp.Json);
        Assert.NotNull(cliente);
        return cliente!;
    }

    private static async Task<(HttpResponseMessage Respuesta, AbonoCreditoRespuesta? Abono)> CrearAbonoAsync(
        HttpClient client,
        int clienteId,
        long montoCentavos,
        string? nota,
        string clave)
    {
        var respuesta = await PruebasHttp.PostJsonAsync(
            client,
            $"/api/creditos/clientes/{clienteId}/abonos",
            new
            {
                claveIdempotencia = clave,
                montoCentavos,
                nota,
            },
            clave);
        AbonoCreditoRespuesta? abono = null;
        if (respuesta.IsSuccessStatusCode)
        {
            abono = await respuesta.Content.ReadFromJsonAsync<AbonoCreditoRespuesta>(PruebasHttp.Json);
        }

        return (respuesta, abono);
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
