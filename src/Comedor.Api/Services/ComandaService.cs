using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Comedor.Api.Configuracion;
using Comedor.Api.Data;
using Comedor.Api.DTOs;
using Comedor.Api.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comedor.Api.Services;

public sealed record ResultadoCreacionComanda(
    int Codigo,
    ComandaResumenDto? Comanda,
    string? Titulo,
    string? Detalle);

public sealed record ResultadoListaComandas(
    int Codigo,
    ListaComandasDto? Lista,
    string? Titulo,
    string? Detalle);

public sealed record ResultadoAdicionComanda(
    int Codigo,
    AdicionComandaDto? Adicion,
    string? Titulo,
    string? Detalle);

public sealed record ResultadoComandaCredito(
    int Codigo,
    ComandaDetalleDto? Comanda,
    string? Titulo,
    string? Detalle);

public sealed class ComandaService
{
    private const int MaxLineas = 100;
    private const int MaxCantidadPorLinea = 99;
    private const int MaxCantidadPlatos = 50;
    private const long CargoEmpaqueParaLlevarCentavos = 500;

    // Bloqueo en proceso compartido con operaciones de crédito y numeración.
    private static readonly SemaphoreSlim BloqueoCreacion = BloqueoComedor.Comandas;

    private readonly ComedorDbContext _db;
    private readonly RelojComedor _reloj;
    private readonly PrintQueueSignal _cola;
    private readonly ComedorOptions _opciones;
    private readonly ILogger<ComandaService> _log;

    public ComandaService(
        ComedorDbContext db,
        RelojComedor reloj,
        PrintQueueSignal cola,
        ComedorOptions opciones,
        ILogger<ComandaService> log)
    {
        _db = db;
        _reloj = reloj;
        _cola = cola;
        _opciones = opciones;
        _log = log;
    }

    public async Task<ResultadoCreacionComanda> CrearAsync(
        CrearComandaRequest? solicitud,
        string? claveCabecera,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return Error(400, "Solicitud inválida", "El cuerpo de la solicitud es obligatorio.");
        }

        var clave = (string.IsNullOrWhiteSpace(claveCabecera) ? solicitud.ClaveIdempotencia : claveCabecera)?.Trim();
        if (string.IsNullOrWhiteSpace(clave))
        {
            return Error(
                400,
                "Solicitud inválida",
                "Falta la clave de idempotencia. Envíela en la cabecera 'Idempotency-Key' o en el campo 'claveIdempotencia'.");
        }

        if (clave.Length > 100)
        {
            return Error(400, "Solicitud inválida", "La clave de idempotencia no puede superar 100 caracteres.");
        }

        if (!TryParseEnumPorNombre<TipoPedido>(solicitud.TipoPedido, out var tipoPedido))
        {
            return Error(400, "Solicitud inválida", "El tipo de pedido debe ser PARA_AQUI o PARA_LLEVAR.");
        }

        var clienteCreditoId = solicitud.ClienteCreditoId;
        if (clienteCreditoId is <= 0)
        {
            return Error(400, "Solicitud inválida", "El cliente de crédito indicado no es válido.");
        }

        var nombre = (solicitud.NombreCliente ?? string.Empty).Trim();
        if ((clienteCreditoId is null && nombre.Length < 1)
            || nombre.Length > 80
            || nombre.Any(char.IsControl))
        {
            return Error(400, "Solicitud inválida", "El nombre del cliente es obligatorio y debe tener entre 1 y 80 caracteres.");
        }

        var observaciones = string.IsNullOrWhiteSpace(solicitud.ObservacionesGenerales)
            ? null
            : solicitud.ObservacionesGenerales.Trim();

        if (observaciones is { Length: > 300 })
        {
            return Error(400, "Solicitud inválida", "Las observaciones generales no pueden superar 300 caracteres.");
        }

        if (solicitud.CantidadPlatos is < 1 or > MaxCantidadPlatos)
        {
            return Error(
                400,
                "Solicitud inválida",
                $"La cantidad de platos debe estar entre 1 y {MaxCantidadPlatos}.");
        }

        var cantidadPlatos = solicitud.CantidadPlatos;

        var lineas = NormalizarLineas(
            solicitud.Lineas,
            "La comanda debe tener al menos un producto.",
            out var detalleLineas);

        if (lineas is null)
        {
            return Error(400, "Solicitud inválida", detalleLineas ?? "Revise las líneas.");
        }

        var huella = CalcularHuella(tipoPedido, nombre, observaciones, lineas, cantidadPlatos, clienteCreditoId);

        await BloqueoCreacion.WaitAsync(ct);
        try
        {
            var existente = await _db.Comandas
                .AsNoTracking()
                .Include(c => c.TrabajosImpresion)
                .SingleOrDefaultAsync(c => c.ClaveIdempotencia == clave, ct);

            if (existente is not null)
            {
                return CompararExistente(existente, huella);
            }

            if (clienteCreditoId is int creditoId)
            {
                var clienteCredito = await _db.ClientesCredito
                    .AsNoTracking()
                    .SingleOrDefaultAsync(c => c.Id == creditoId, ct);
                if (clienteCredito is null || !clienteCredito.Activo)
                {
                    return Error(
                        400,
                        "Cliente de crédito inválido",
                        "El cliente de crédito no existe o está inactivo.");
                }

                nombre = clienteCredito.Nombre;
            }

            var validacion = await ValidarProductosAsync(lineas, ct);
            if (!validacion.Ok)
            {
                return Error(400, validacion.Titulo!, validacion.Detalle!);
            }

            var productos = validacion.Productos;
            var lineasValidadas = validacion.Lineas;

            var fechaOperativa = _reloj.FechaOperativaActual();
            var ahora = _reloj.AhoraUtc.UtcDateTime;

            Comanda? creada = null;

            for (var intento = 1; intento <= 3; intento++)
            {
                _db.ChangeTracker.Clear();

                var comanda = ConstruirComanda(
                    tipoPedido,
                    nombre,
                    observaciones,
                    clave,
                    huella,
                    fechaOperativa,
                    ahora,
                    cantidadPlatos,
                    lineasValidadas,
                    productos,
                    clienteCreditoId);

                await using var transaccion = await _db.Database.BeginTransactionAsync(ct);
                try
                {
                    var ultimoNumero = await _db.Comandas
                        .Where(c => c.FechaOperativa == fechaOperativa)
                        .MaxAsync(c => (int?)c.NumeroDiario, ct) ?? 0;

                    comanda.NumeroDiario = ultimoNumero + 1;
                    _db.Comandas.Add(comanda);
                    await _db.SaveChangesAsync(ct);

                    if (clienteCreditoId is int creditoIdSync)
                    {
                        await CreditosService.SincronizarEstadosCreditoAsync(_db, creditoIdSync, ct);
                        await _db.SaveChangesAsync(ct);
                    }

                    await transaccion.CommitAsync(ct);
                    creada = comanda;
                    break;
                }
                catch (DbUpdateException ex) when (EsConflictoClaveIdempotencia(ex))
                {
                    await transaccion.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();

                    var otro = await _db.Comandas
                        .AsNoTracking()
                        .Include(c => c.TrabajosImpresion)
                        .SingleOrDefaultAsync(c => c.ClaveIdempotencia == clave, ct);

                    if (otro is not null)
                    {
                        return CompararExistente(otro, huella);
                    }

                    throw;
                }
                catch (DbUpdateException ex) when (EsConflictoNumeracion(ex) && intento < 3)
                {
                    await transaccion.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();
                    _log.LogWarning(ex, "Conflicto de numeración diaria; reintentando intento {Intento}.", intento + 1);
                    await Task.Delay(25 * intento, ct);
                }
            }

            if (creada is null)
            {
                throw new InvalidOperationException("No se pudo asignar el número diario de la comanda.");
            }

            _log.LogInformation(
                "Comanda {NumeroDiario}/{FechaOperativa} creada con id {ComandaId} y trabajo de impresión pendiente.",
                creada.NumeroDiario,
                creada.FechaOperativa,
                creada.Id);

            _cola.Notificar();
            return new ResultadoCreacionComanda(201, MapearResumen(creada), null, null);
        }
        finally
        {
            BloqueoCreacion.Release();
        }
    }

    public async Task<ResultadoAdicionComanda> AgregarAdicionAsync(
        Guid comandaId,
        CrearAdicionRequest? solicitud,
        string? claveCabecera,
        CancellationToken ct)
    {
        if (solicitud is null)
        {
            return ErrorAdicion(400, "Solicitud inválida", "El cuerpo de la solicitud es obligatorio.");
        }

        var clave = (string.IsNullOrWhiteSpace(claveCabecera) ? solicitud.ClaveIdempotencia : claveCabecera)?.Trim();
        if (string.IsNullOrWhiteSpace(clave))
        {
            return ErrorAdicion(
                400,
                "Solicitud inválida",
                "Falta la clave de idempotencia. Envíela en la cabecera 'Idempotency-Key' o en el campo 'claveIdempotencia'.");
        }

        if (clave.Length > 100)
        {
            return ErrorAdicion(400, "Solicitud inválida", "La clave de idempotencia no puede superar 100 caracteres.");
        }

        var lineas = NormalizarLineas(
            solicitud.Lineas,
            "La adición debe incluir al menos un producto.",
            out var detalleLineas);

        if (lineas is null)
        {
            return ErrorAdicion(400, "Solicitud inválida", detalleLineas ?? "Revise las líneas.");
        }

        var huella = CalcularHuellaAdicion(comandaId, lineas);

        await BloqueoCreacion.WaitAsync(ct);
        try
        {
            var existente = await _db.AdicionesComanda
                .AsNoTracking()
                .Include(a => a.Comanda)
                .ThenInclude(c => c!.TrabajosImpresion)
                .SingleOrDefaultAsync(a => a.ClaveIdempotencia == clave, ct);

            if (existente is not null)
            {
                return CompararExistenteAdicion(existente, huella);
            }

            var comanda = await _db.Comandas
                .Include(c => c.Detalles)
                .Include(c => c.TrabajosImpresion)
                .SingleOrDefaultAsync(c => c.Id == comandaId, ct);

            if (comanda is null)
            {
                return ErrorAdicion(
                    404,
                    "Comanda no encontrada",
                    "No existe una comanda con ese identificador.");
            }

            if (comanda.EstadoPago is not (EstadoPago.SIN_PAGAR or EstadoPago.A_CREDITO))
            {
                return ErrorAdicion(
                    409,
                    "Comanda pagada",
                    "No se pueden agregar productos a una comanda que ya está pagada.");
            }

            if (comanda.CantidadPlatos != 1)
            {
                return ErrorAdicion(
                    409,
                    "Comanda con varios platos",
                    "Solo se pueden agregar productos a comandas con cantidad de platos igual a 1.");
            }

            var validacion = await ValidarProductosAsync(lineas, ct);
            if (!validacion.Ok)
            {
                return ErrorAdicion(400, validacion.Titulo!, validacion.Detalle!);
            }

            var ahora = _reloj.AhoraUtc.UtcDateTime;
            AdicionComanda? adicionCreada = null;

            await using var transaccion = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                var maxDetalle = comanda.Detalles.Count == 0 ? 0 : comanda.Detalles.Max(d => d.NumeroRonda);
                var maxTrabajo = comanda.TrabajosImpresion.Count == 0
                    ? 0
                    : comanda.TrabajosImpresion.Max(t => t.NumeroRonda);
                var maxAdicion = await _db.AdicionesComanda
                    .Where(a => a.ComandaId == comandaId)
                    .MaxAsync(a => (int?)a.NumeroRonda, ct) ?? 0;
                var nuevaRonda = Math.Max(1, Math.Max(maxDetalle, Math.Max(maxTrabajo, maxAdicion))) + 1;

                long subtotalAdicion = 0;
                foreach (var linea in validacion.Lineas)
                {
                    var producto = validacion.Productos[linea.ProductoId];
                    var subtotal = checked(producto.PrecioCentavos * linea.Cantidad);
                    subtotalAdicion = checked(subtotalAdicion + subtotal);

                    comanda.Detalles.Add(new DetalleComanda
                    {
                        ComandaId = comanda.Id,
                        NumeroRonda = nuevaRonda,
                        ProductoId = producto.Id,
                        NombreProducto = producto.Nombre,
                        Cantidad = linea.Cantidad,
                        PrecioUnitarioCentavos = producto.PrecioCentavos,
                        SubtotalCentavos = subtotal,
                        Observaciones = linea.Observaciones,
                    });
                }

                comanda.TotalCentavos = checked(comanda.TotalCentavos + subtotalAdicion);

                var maxIntento = comanda.TrabajosImpresion.Count == 0
                    ? 0
                    : comanda.TrabajosImpresion.Max(t => t.NumeroIntento);
                var trabajo = new TrabajoImpresion
                {
                    ComandaId = comanda.Id,
                    NumeroIntento = maxIntento + 1,
                    NumeroRonda = nuevaRonda,
                    TipoImpresion = TipoImpresion.ADICION,
                    Estado = EstadoImpresion.PENDIENTE,
                    FechaCreacion = ahora,
                };
                comanda.TrabajosImpresion.Add(trabajo);

                var adicion = new AdicionComanda
                {
                    ComandaId = comanda.Id,
                    Comanda = comanda,
                    NumeroRonda = nuevaRonda,
                    ClaveIdempotencia = clave,
                    HuellaSolicitud = huella,
                    SubtotalCentavos = subtotalAdicion,
                    FechaCreacion = ahora,
                    TrabajoImpresionId = trabajo.Id,
                    TrabajoImpresion = trabajo,
                };
                _db.AdicionesComanda.Add(adicion);

                await _db.SaveChangesAsync(ct);
                if (comanda.ClienteCreditoId is int creditoId)
                {
                    await CreditosService.SincronizarEstadosCreditoAsync(_db, creditoId, ct);
                    await _db.SaveChangesAsync(ct);
                }

                await transaccion.CommitAsync(ct);
                adicionCreada = adicion;
            }
            catch (DbUpdateException ex) when (EsConflictoClaveIdempotencia(ex))
            {
                await transaccion.RollbackAsync(ct);
                _db.ChangeTracker.Clear();

                var otro = await _db.AdicionesComanda
                    .AsNoTracking()
                    .Include(a => a.Comanda)
                    .ThenInclude(c => c!.TrabajosImpresion)
                    .SingleOrDefaultAsync(a => a.ClaveIdempotencia == clave, ct);

                if (otro is not null)
                {
                    return CompararExistenteAdicion(otro, huella);
                }

                throw;
            }

            _log.LogInformation(
                "Adición {NumeroRonda} agregada a la comanda {NumeroDiario}/{FechaOperativa} (id {ComandaId}); subtotal {SubtotalCentavos} centavos.",
                adicionCreada!.NumeroRonda,
                comanda.NumeroDiario,
                comanda.FechaOperativa,
                comanda.Id,
                adicionCreada.SubtotalCentavos);

            _cola.Notificar();
            return new ResultadoAdicionComanda(201, MapearAdicion(adicionCreada, reutilizada: false), null, null);
        }
        finally
        {
            BloqueoCreacion.Release();
        }
    }

    public async Task<ResultadoComandaCredito> PasarACreditoAsync(
        Guid comandaId,
        int? clienteCreditoId,
        CancellationToken ct)
    {
        if (clienteCreditoId is null or <= 0)
        {
            return ErrorCredito(400, "Solicitud inválida", "Debe indicar un cliente de crédito válido.");
        }

        await BloqueoCreacion.WaitAsync(ct);
        try
        {
            var comanda = await _db.Comandas
                .Include(c => c.Detalles)
                .Include(c => c.TrabajosImpresion)
                .SingleOrDefaultAsync(c => c.Id == comandaId, ct);

            if (comanda is null)
            {
                return ErrorCredito(404, "Comanda no encontrada", "No existe una comanda con ese identificador.");
            }

            if (comanda.ClienteCreditoId is not null)
            {
                return ErrorCredito(409, "Comanda ya asignada", "La comanda ya está asignada a una cuenta de crédito.");
            }

            if (comanda.EstadoPago != EstadoPago.SIN_PAGAR)
            {
                return ErrorCredito(
                    409,
                    "Estado de pago inválido",
                    "Solo se pueden pasar a crédito comandas que están SIN_PAGAR.");
            }

            var cliente = await _db.ClientesCredito
                .AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == clienteCreditoId.Value, ct);
            if (cliente is null || !cliente.Activo)
            {
                return ErrorCredito(
                    400,
                    "Cliente de crédito inválido",
                    "El cliente de crédito no existe o está inactivo.");
            }

            await using var transaccion = await _db.Database.BeginTransactionAsync(ct);
            comanda.ClienteCreditoId = cliente.Id;
            comanda.EstadoPago = EstadoPago.A_CREDITO;
            comanda.FechaPago = null;
            comanda.NombreCliente = cliente.Nombre;
            await _db.SaveChangesAsync(ct);

            await CreditosService.SincronizarEstadosCreditoAsync(_db, cliente.Id, ct);
            await _db.SaveChangesAsync(ct);
            await transaccion.CommitAsync(ct);

            return new ResultadoComandaCredito(200, MapearDetalle(comanda), null, null);
        }
        finally
        {
            BloqueoCreacion.Release();
        }
    }

    public async Task<ResultadoListaComandas> ListarAsync(
        string? fecha,
        string? estadoPago,
        string? q,
        int pagina,
        CancellationToken ct)
    {
        if (pagina < 1)
        {
            return new ResultadoListaComandas(400, null, "Solicitud inválida", "La página debe ser mayor o igual a 1.");
        }

        var consulta = _db.Comandas
            .AsNoTracking()
            .Include(c => c.TrabajosImpresion)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(fecha))
        {
            try
            {
                _ = RelojComedor.ParsearFecha(fecha);
            }
            catch (FormatException ex)
            {
                return new ResultadoListaComandas(400, null, "Solicitud inválida", ex.Message);
            }

            consulta = consulta.Where(c => c.FechaOperativa == fecha);
        }
        else if (string.IsNullOrWhiteSpace(q))
        {
            var hoy = _reloj.FechaOperativaActual();
            consulta = consulta.Where(c => c.FechaOperativa == hoy);
        }

        if (!string.IsNullOrWhiteSpace(estadoPago))
        {
            if (!TryParseEnumPorNombre<EstadoPago>(estadoPago, out var estado))
            {
                return new ResultadoListaComandas(
                    400,
                    null,
                    "Solicitud inválida",
                    "El estado de pago debe ser SIN_PAGAR, A_CREDITO o PAGADA.");
            }

            consulta = consulta.Where(c => c.EstadoPago == estado);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var buscado = q.Trim();
            if (buscado.Length > 80)
            {
                return new ResultadoListaComandas(
                    400,
                    null,
                    "Solicitud inválida",
                    "La búsqueda no puede superar 80 caracteres.");
            }

            var patron = $"%{buscado}%";
            if (int.TryParse(buscado, out var numero))
            {
                consulta = consulta.Where(c =>
                    c.NumeroDiario == numero || EF.Functions.Like(c.NombreCliente, patron));
            }
            else
            {
                consulta = consulta.Where(c => EF.Functions.Like(c.NombreCliente, patron));
            }
        }

        var total = await consulta.CountAsync(ct);
        var tamano = _opciones.PaginaComandas;
        var items = await consulta
            .OrderByDescending(c => c.FechaCreacion)
            .ThenByDescending(c => c.NumeroDiario)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .ToListAsync(ct);

        return new ResultadoListaComandas(
            200,
            new ListaComandasDto(pagina, tamano, total, items.Select(c => MapearResumen(c)).ToArray()),
            null,
            null);
    }

    public async Task<ComandaDetalleDto?> ObtenerDetalleAsync(Guid id, CancellationToken ct)
    {
        var comanda = await _db.Comandas
            .AsNoTracking()
            .Include(c => c.Detalles)
            .Include(c => c.TrabajosImpresion)
            .SingleOrDefaultAsync(c => c.Id == id, ct);

        return comanda is null ? null : MapearDetalle(comanda);
    }

    public async Task<ComandaDetalleDto?> ObtenerDetallePorNumeroAsync(
        string fecha,
        int numero,
        CancellationToken ct)
    {
        var comanda = await _db.Comandas
            .AsNoTracking()
            .Include(c => c.Detalles)
            .Include(c => c.TrabajosImpresion)
            .SingleOrDefaultAsync(c => c.FechaOperativa == fecha && c.NumeroDiario == numero, ct);

        return comanda is null ? null : MapearDetalle(comanda);
    }

    public async Task<ComandaDetalleDto?> MarcarPagadaAsync(Guid id, CancellationToken ct)
    {
        var existe = await _db.Comandas.AnyAsync(c => c.Id == id, ct);
        if (!existe)
        {
            return null;
        }

        var ahora = _reloj.AhoraUtc.UtcDateTime;
        await _db.Comandas
            .Where(c => c.Id == id && c.EstadoPago == EstadoPago.SIN_PAGAR)
            .ExecuteUpdateAsync(
                actualizacion => actualizacion
                    .SetProperty(c => c.EstadoPago, EstadoPago.PAGADA)
                    .SetProperty(c => c.FechaPago, ahora),
                ct);

        return await ObtenerDetalleAsync(id, ct);
    }

    public async Task<ReimpresionRespuesta?> CrearReimpresionAsync(Guid comandaId, CancellationToken ct)
    {
        var existe = await _db.Comandas.AnyAsync(c => c.Id == comandaId, ct);
        if (!existe)
        {
            return null;
        }

        var ultimoIntento = await _db.TrabajosImpresion
            .Where(t => t.ComandaId == comandaId)
            .MaxAsync(t => (int?)t.NumeroIntento, ct) ?? 0;
        var ultimaRonda = await _db.TrabajosImpresion
            .Where(t => t.ComandaId == comandaId)
            .MaxAsync(t => (int?)t.NumeroRonda, ct) ?? 1;

        var trabajo = new TrabajoImpresion
        {
            ComandaId = comandaId,
            NumeroIntento = ultimoIntento + 1,
            NumeroRonda = Math.Max(1, ultimaRonda),
            TipoImpresion = TipoImpresion.REIMPRESION,
            Estado = EstadoImpresion.PENDIENTE,
            FechaCreacion = _reloj.AhoraUtc.UtcDateTime,
        };

        _db.TrabajosImpresion.Add(trabajo);
        await _db.SaveChangesAsync(ct);
        _cola.Notificar();

        _log.LogInformation(
            "Reimpresión manual creada para la comanda {ComandaId}: trabajo {TrabajoId}, intento {Intento}.",
            comandaId,
            trabajo.Id,
            trabajo.NumeroIntento);

        return new ReimpresionRespuesta(trabajo.Id, trabajo.NumeroIntento, trabajo.Estado.ToString());
    }

    private static Comanda ConstruirComanda(
        TipoPedido tipoPedido,
        string nombre,
        string? observaciones,
        string clave,
        string huella,
        string fechaOperativa,
        DateTime ahora,
        int cantidadPlatos,
        IReadOnlyList<LineaNormalizada> lineas,
        IReadOnlyDictionary<int, Producto> productos,
        int? clienteCreditoId = null)
    {
        var comanda = new Comanda
        {
            FechaOperativa = fechaOperativa,
            TipoPedido = tipoPedido,
            NombreCliente = nombre,
            ObservacionesGenerales = observaciones,
            ClienteCreditoId = clienteCreditoId,
            FechaCreacion = ahora,
            CantidadPlatos = cantidadPlatos,
            EstadoPago = clienteCreditoId is null ? EstadoPago.SIN_PAGAR : EstadoPago.A_CREDITO,
            ClaveIdempotencia = clave,
            HuellaSolicitud = huella,
        };

        long total = 0;
        foreach (var linea in lineas)
        {
            var producto = productos[linea.ProductoId];
            var cantidad = checked(linea.Cantidad * cantidadPlatos);
            var subtotal = checked(producto.PrecioCentavos * cantidad);
            total = checked(total + subtotal);

            comanda.Detalles.Add(new DetalleComanda
            {
                ComandaId = comanda.Id,
                NumeroRonda = 1,
                ProductoId = producto.Id,
                NombreProducto = producto.Nombre,
                Cantidad = cantidad,
                PrecioUnitarioCentavos = producto.PrecioCentavos,
                SubtotalCentavos = subtotal,
                Observaciones = linea.Observaciones,
            });
        }

        var cargoEmpaque = tipoPedido == TipoPedido.PARA_LLEVAR
            ? checked(CargoEmpaqueParaLlevarCentavos * cantidadPlatos)
            : 0;

        comanda.CargoEmpaqueCentavos = cargoEmpaque;
        comanda.TotalCentavos = checked(total + cargoEmpaque);
        comanda.TrabajosImpresion.Add(new TrabajoImpresion
        {
            ComandaId = comanda.Id,
            NumeroIntento = 1,
            NumeroRonda = 1,
            TipoImpresion = TipoImpresion.ORIGINAL,
            Estado = EstadoImpresion.PENDIENTE,
            FechaCreacion = ahora,
        });

        return comanda;
    }

    private static ResultadoCreacionComanda CompararExistente(Comanda existente, string huella)
    {
        if (!string.Equals(existente.HuellaSolicitud, huella, StringComparison.Ordinal))
        {
            return Error(
                409,
                "Conflicto de idempotencia",
                "La clave de idempotencia ya fue usada con datos distintos. No se creó ni modificó ninguna comanda.");
        }

        return new ResultadoCreacionComanda(
            200,
            MapearResumen(existente, reutilizada: true),
            null,
            null);
    }

    private static string CalcularHuella(
        TipoPedido tipoPedido,
        string nombre,
        string? observaciones,
        IReadOnlyList<LineaNormalizada> lineas,
        int cantidadPlatos,
        int? clienteCreditoId = null)
    {
        var canonico = new
        {
            tipoPedido = tipoPedido.ToString(),
            nombre,
            observaciones,
            cantidadPlatos,
            clienteCreditoId,
            lineas = lineas
                .Select(l => new { l.ProductoId, l.Cantidad, l.Observaciones })
                .OrderBy(l => l.ProductoId)
                .ThenBy(l => l.Observaciones, StringComparer.Ordinal)
                .ThenBy(l => l.Cantidad)
                .ToArray(),
        };

        var json = JsonSerializer.Serialize(canonico);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static List<LineaNormalizada>? NormalizarLineas(
        IReadOnlyList<CrearComandaLineaDto>? solicitudLineas,
        string mensajeSinLineas,
        out string? detalle)
    {
        detalle = null;
        if (solicitudLineas is null || solicitudLineas.Count == 0)
        {
            detalle = mensajeSinLineas;
            return null;
        }

        if (solicitudLineas.Count > MaxLineas)
        {
            detalle = $"La comanda no puede tener más de {MaxLineas} líneas.";
            return null;
        }

        var lineas = new List<LineaNormalizada>();
        foreach (var linea in solicitudLineas)
        {
            if (linea is null || linea.ProductoId <= 0)
            {
                detalle = "Todas las líneas deben indicar un producto válido.";
                return null;
            }

            if (linea.Cantidad is < 1 or > MaxCantidadPorLinea)
            {
                detalle = $"La cantidad de cada línea debe estar entre 1 y {MaxCantidadPorLinea}.";
                return null;
            }

            var observacionLinea = string.IsNullOrWhiteSpace(linea.Observaciones)
                ? null
                : linea.Observaciones.Trim();

            if (observacionLinea is { Length: > 200 })
            {
                detalle = "Las observaciones de una línea no pueden superar 200 caracteres.";
                return null;
            }

            lineas.Add(new LineaNormalizada(linea.ProductoId, linea.Cantidad, observacionLinea));
        }

        return lineas;
    }

    private async Task<ResultadoValidacionProductos> ValidarProductosAsync(
        IReadOnlyList<LineaNormalizada> lineas,
        CancellationToken ct)
    {
        var idsProductos = lineas.Select(l => l.ProductoId).Distinct().ToArray();
        var productos = await _db.Productos
            .AsNoTracking()
            .Include(p => p.Categoria)
            .Where(p => idsProductos.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        var lineasValidadas = new List<LineaNormalizada>(lineas.Count);
        foreach (var linea in lineas)
        {
            if (!productos.TryGetValue(linea.ProductoId, out var producto))
            {
                return new ResultadoValidacionProductos(
                    false,
                    productos,
                    lineasValidadas,
                    "Solicitud inválida",
                    $"El producto {linea.ProductoId} no existe.");
            }

            if (!producto.Activo || producto.Categoria is null || !producto.Categoria.Activa)
            {
                return new ResultadoValidacionProductos(
                    false,
                    productos,
                    lineasValidadas,
                    "Solicitud inválida",
                    $"El producto '{producto.Nombre}' no está disponible.");
            }

            var observacion = linea.Observaciones;
            if (producto.OpcionesPreparacion.Count > 0)
            {
                if (string.IsNullOrWhiteSpace(observacion))
                {
                    return new ResultadoValidacionProductos(
                        false,
                        productos,
                        lineasValidadas,
                        "Preparación requerida",
                        $"El producto '{producto.Nombre}' requiere elegir una preparación: " +
                        $"{string.Join(", ", producto.OpcionesPreparacion)}.");
                }

                var opcion = producto.OpcionesPreparacion
                    .FirstOrDefault(o => string.Equals(o, observacion, StringComparison.OrdinalIgnoreCase));

                if (opcion is null)
                {
                    return new ResultadoValidacionProductos(
                        false,
                        productos,
                        lineasValidadas,
                        "Preparación inválida",
                        $"La preparación '{observacion}' no es válida para '{producto.Nombre}'. " +
                        $"Opciones: {string.Join(", ", producto.OpcionesPreparacion)}.");
                }

                observacion = opcion;
            }

            lineasValidadas.Add(linea with { Observaciones = observacion });
        }

        return new ResultadoValidacionProductos(true, productos, lineasValidadas, null, null);
    }

    private static string CalcularHuellaAdicion(Guid comandaId, IReadOnlyList<LineaNormalizada> lineas)
    {
        var canonico = new
        {
            comandaId,
            lineas = lineas
                .Select(l => new { l.ProductoId, l.Cantidad, l.Observaciones })
                .OrderBy(l => l.ProductoId)
                .ThenBy(l => l.Observaciones, StringComparer.Ordinal)
                .ThenBy(l => l.Cantidad)
                .ToArray(),
        };

        var json = JsonSerializer.Serialize(canonico);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static ResultadoAdicionComanda CompararExistenteAdicion(AdicionComanda existente, string huella)
    {
        if (!string.Equals(existente.HuellaSolicitud, huella, StringComparison.Ordinal))
        {
            return ErrorAdicion(
                409,
                "Conflicto de idempotencia",
                "La clave de idempotencia ya fue usada con datos distintos. No se agregó ni modificó ninguna línea.");
        }

        return new ResultadoAdicionComanda(
            200,
            MapearAdicion(existente, reutilizada: true),
            null,
            null);
    }

    private static AdicionComandaDto MapearAdicion(AdicionComanda adicion, bool reutilizada)
    {
        return new AdicionComandaDto(
            adicion.Id,
            adicion.ComandaId,
            adicion.NumeroRonda,
            adicion.SubtotalCentavos,
            adicion.TrabajoImpresionId,
            MapearResumen(adicion.Comanda!, reutilizada),
            reutilizada);
    }

    private static ResultadoAdicionComanda ErrorAdicion(int codigo, string titulo, string detalle) =>
        new(codigo, null, titulo, detalle);

    private static ResultadoComandaCredito ErrorCredito(int codigo, string titulo, string detalle) =>
        new(codigo, null, titulo, detalle);

    private static bool TryParseEnumPorNombre<T>(string? valor, out T resultado) where T : struct, Enum
    {
        resultado = default;
        if (string.IsNullOrWhiteSpace(valor) || int.TryParse(valor, out _))
        {
            return false;
        }

        foreach (var nombre in Enum.GetNames<T>())
        {
            if (string.Equals(nombre, valor, StringComparison.OrdinalIgnoreCase))
            {
                resultado = Enum.Parse<T>(nombre);
                return true;
            }
        }

        return false;
    }

    private static bool EsConflictoClaveIdempotencia(DbUpdateException ex)
    {
        return ex.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite
               && sqlite.Message.Contains("ClaveIdempotencia", StringComparison.OrdinalIgnoreCase);
    }

    private static bool EsConflictoNumeracion(DbUpdateException ex)
    {
        return ex.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite
               && sqlite.Message.Contains("NumeroDiario", StringComparison.OrdinalIgnoreCase);
    }

    private static ResultadoCreacionComanda Error(int codigo, string titulo, string detalle) =>
        new(codigo, null, titulo, detalle);

    public static ComandaResumenDto MapearResumen(Comanda comanda, bool reutilizada = false)
    {
        var ultimoTrabajo = comanda.TrabajosImpresion
            .OrderByDescending(t => t.FechaCreacion)
            .ThenByDescending(t => t.NumeroIntento)
            .FirstOrDefault();

        return new ComandaResumenDto(
            comanda.Id,
            comanda.FechaOperativa,
            comanda.NumeroDiario,
            comanda.TipoPedido.ToString(),
            comanda.NombreCliente,
            comanda.TotalCentavos,
            comanda.CargoEmpaqueCentavos,
            comanda.CantidadPlatos,
            comanda.EstadoPago.ToString(),
            (ultimoTrabajo?.Estado ?? EstadoImpresion.PENDIENTE).ToString(),
            comanda.FechaCreacion,
            comanda.FechaPago,
            reutilizada,
            comanda.ClienteCreditoId);
    }

    public static TrabajoImpresionDto MapearTrabajo(TrabajoImpresion trabajo)
    {
        return new TrabajoImpresionDto(
            trabajo.Id,
            trabajo.NumeroIntento,
            trabajo.TipoImpresion.ToString(),
            trabajo.Estado.ToString(),
            trabajo.FechaCreacion,
            trabajo.FechaEnvio,
            trabajo.FechaResultado,
            trabajo.IdTransporte,
            trabajo.MensajeError,
            trabajo.FechaReporte,
            trabajo.NumeroRonda);
    }

    private static ComandaDetalleDto MapearDetalle(Comanda comanda)
    {
        var lineas = comanda.Detalles
            .OrderBy(d => d.Id)
            .Select(d => new LineaComandaDto(
                d.Id,
                d.ProductoId,
                d.NombreProducto,
                d.Cantidad,
                d.PrecioUnitarioCentavos,
                d.SubtotalCentavos,
                d.Observaciones,
                d.NumeroRonda))
            .ToArray();

        var trabajos = comanda.TrabajosImpresion
            .OrderByDescending(t => t.FechaCreacion)
            .ThenByDescending(t => t.NumeroIntento)
            .Select(MapearTrabajo)
            .ToArray();

        return new ComandaDetalleDto(MapearResumen(comanda), lineas, trabajos, comanda.CantidadPlatos);
    }

    private sealed record LineaNormalizada(int ProductoId, int Cantidad, string? Observaciones);

    private sealed record ResultadoValidacionProductos(
        bool Ok,
        Dictionary<int, Producto> Productos,
        List<LineaNormalizada> Lineas,
        string? Titulo,
        string? Detalle);
}
