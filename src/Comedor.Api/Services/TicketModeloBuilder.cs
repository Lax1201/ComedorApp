using System.Globalization;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Comedor.Printing;

namespace Comedor.Api.Services;

public static class TicketModeloBuilder
{
    public static TicketCocinaModelo CrearComanda(Comanda comanda, RelojComedor reloj, bool reimpresion)
    {
        ArgumentNullException.ThrowIfNull(comanda);
        ArgumentNullException.ThrowIfNull(reloj);

        return new TicketCocinaModelo
        {
            Numero = comanda.NumeroDiario,
            FechaHoraLocal = reloj.ConvertirALocal(comanda.FechaCreacion),
            TipoPedido = comanda.TipoPedido == TipoPedido.PARA_AQUI
                ? TiposPedidoCocina.ParaAqui
                : TiposPedidoCocina.ParaLlevar,
            NombreCliente = comanda.NombreCliente,
            ObservacionesGenerales = comanda.ObservacionesGenerales,
            TotalCentavos = comanda.TotalCentavos,
            CantidadPlatos = comanda.CantidadPlatos,
            CargoEmpaqueCentavos = comanda.CargoEmpaqueCentavos,
            Reimpresion = reimpresion,
            Lineas = comanda.Detalles
                .OrderBy(d => d.Id)
                .Select(d => new LineaTicketCocina
                {
                    Cantidad = d.Cantidad,
                    Producto = d.NombreProducto,
                    Observaciones = d.Observaciones,
                })
                .ToArray(),
        };
    }

    public static TicketCocinaModelo CrearAdicion(
        Comanda comanda,
        TrabajoImpresion trabajo,
        RelojComedor reloj)
    {
        ArgumentNullException.ThrowIfNull(comanda);
        ArgumentNullException.ThrowIfNull(trabajo);
        ArgumentNullException.ThrowIfNull(reloj);

        var lineas = comanda.Detalles
            .Where(d => d.NumeroRonda == trabajo.NumeroRonda)
            .OrderBy(d => d.Id)
            .ToArray();

        return new TicketCocinaModelo
        {
            Numero = comanda.NumeroDiario,
            FechaHoraLocal = reloj.ConvertirALocal(trabajo.FechaCreacion),
            TipoPedido = comanda.TipoPedido == TipoPedido.PARA_AQUI
                ? TiposPedidoCocina.ParaAqui
                : TiposPedidoCocina.ParaLlevar,
            NombreCliente = comanda.NombreCliente,
            ObservacionesGenerales = null,
            TotalCentavos = comanda.TotalCentavos,
            CantidadPlatos = 1,
            CargoEmpaqueCentavos = 0,
            EsAdicion = true,
            NumeroRonda = trabajo.NumeroRonda,
            SubtotalAdicionCentavos = lineas.Sum(d => d.SubtotalCentavos),
            Reimpresion = false,
            Lineas = lineas
                .Select(d => new LineaTicketCocina
                {
                    Cantidad = d.Cantidad,
                    Producto = d.NombreProducto,
                    Observaciones = d.Observaciones,
                })
                .ToArray(),
        };
    }

    public static TicketCreditoModelo CrearComprobanteCredito(
        ClienteCredito cliente,
        long saldoPendienteCentavos,
        AbonoCredito? ultimoAbono,
        RelojComedor reloj,
        DateTime fechaTrabajo)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(reloj);

        return new TicketCreditoModelo
        {
            NombreCliente = cliente.Nombre,
            Nota = cliente.Nota,
            FechaHoraLocal = reloj.ConvertirALocal(fechaTrabajo),
            SaldoPendienteCentavos = saldoPendienteCentavos,
            UltimoAbonoCentavos = ultimoAbono?.MontoCentavos,
            UltimoAbonoFechaHoraLocal = ultimoAbono is null
                ? null
                : reloj.ConvertirALocal(ultimoAbono.FechaCreacion),
            UltimoAbonoNota = ultimoAbono?.Nota,
        };
    }

    public static TicketReporteDiarioModelo CrearReporte(ReporteDiarioDto reporte, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(reporte);

        return new TicketReporteDiarioModelo
        {
            FechaTexto = fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            CantidadOrdenes = reporte.CantidadOrdenes,
            TotalCentavos = reporte.TotalCentavos,
            Productos = reporte.Productos
                .Select(linea => new LineaReporteDiario
                {
                    NombreProducto = linea.NombreProducto,
                    Cantidad = linea.Cantidad,
                    PrecioUnitarioCentavos = linea.PrecioUnitarioCentavos,
                    SubtotalCentavos = linea.SubtotalCentavos,
                })
                .ToArray(),
            Gastos = (reporte.Gastos ?? [])
                .Select(gasto => new LineaGastoReporteDiario
                {
                    Concepto = gasto.Concepto,
                    MontoCentavos = gasto.MontoCentavos,
                })
                .ToArray(),
            TotalGastosCentavos = reporte.TotalGastosCentavos,
            NetoCentavos = reporte.NetoCentavos,
        };
    }
}
