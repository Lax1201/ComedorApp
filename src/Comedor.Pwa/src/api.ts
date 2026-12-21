import type {
  AbonoCreditoRespuesta,
  AdicionRespuesta,
  Borrador,
  Categoria,
  ClienteCredito,
  ClienteCreditoDetalle,
  ComprobanteCreditoRespuesta,
  GastoMiscelaneo,
  GastosDia,
  ComandaDetalle,
  ComandaResumen,
  EstadoAdmin,
  EstadoImpresionRespuesta,
  GuardarCategoria,
  GuardarPlantilla,
  GuardarProducto,
  LineaCarrito,
  GuardarClienteCredito,
  ListaComandas,
  LoginAdminRespuesta,
  Plantilla,
  PruebaAdminEstado,
  PruebaEnviada,
  Producto,
  ProblemaDetalle,
  ReporteDiario,
  RespaldoAdmin,
  RespuestaReporteImpresion,
  SaludGeneral,
  EntradaTrabajoImpresion,
  TicketPreview,
} from './models';

export class ErrorApi extends Error {
  readonly estado: number;
  readonly detalle?: string;

  constructor(estado: number, mensaje: string, detalle?: string) {
    super(mensaje);
    this.name = 'ErrorApi';
    this.estado = estado;
    this.detalle = detalle;
  }
}

interface OpcionesSolicitud extends RequestInit {
  tokenAdmin?: string;
}

async function solicitar<T>(url: string, opciones: OpcionesSolicitud = {}): Promise<T> {
  const cabeceras = new Headers(opciones.headers);
  if (opciones.body !== undefined && !cabeceras.has('Content-Type')) {
    cabeceras.set('Content-Type', 'application/json');
  }
  if (opciones.tokenAdmin) {
    cabeceras.set('X-Comedor-Token', opciones.tokenAdmin);
  }

  let respuesta: Response;
  try {
    respuesta = await fetch(url, { ...opciones, headers: cabeceras });
  } catch {
    throw new ErrorApi(
      0,
      'Sin conexión con el servidor. Revise la red Wi-Fi e intente de nuevo.',
      'No se pudo completar la solicitud. El pedido sigue en el dispositivo; reintente con la misma clave.',
    );
  }

  if (!respuesta.ok) {
    let problema: ProblemaDetalle | null = null;
    try {
      problema = (await respuesta.json()) as ProblemaDetalle;
    } catch {
      problema = null;
    }

    throw new ErrorApi(
      respuesta.status,
      problema?.title ?? `Error del servidor (${respuesta.status}).`,
      problema?.detail,
    );
  }

  if (respuesta.status === 204) {
    return undefined as T;
  }

  return (await respuesta.json()) as T;
}

function consulta(parametros: Record<string, string | number | undefined | null>): string {
  const partes = new URLSearchParams();
  for (const [clave, valor] of Object.entries(parametros)) {
    if (valor !== undefined && valor !== null && String(valor).trim() !== '') {
      partes.set(clave, String(valor));
    }
  }

  const cadena = partes.toString();
  return cadena ? `?${cadena}` : '';
}

function cuerpoCrearComanda(borrador: Borrador, clave: string): string {
  return JSON.stringify({
    tipoPedido: borrador.tipo,
    nombreCliente: borrador.nombreCliente.trim(),
    observacionesGenerales: borrador.observacionesGenerales,
    cantidadPlatos: borrador.cantidadPlatos,
    clienteCreditoId: borrador.clienteCreditoId ?? null,
    lineas: borrador.lineas.map((linea) => ({
      productoId: linea.productoId,
      cantidad: linea.cantidad,
      observaciones: linea.observaciones.trim() || null,
    })),
    claveIdempotencia: clave,
  });
}

export const api = {
  salud(): Promise<SaludGeneral> {
    return solicitar('/api/salud');
  },

  estadoImpresion(): Promise<EstadoImpresionRespuesta> {
    return solicitar('/api/impresion/estado');
  },

  categorias(): Promise<Categoria[]> {
    return solicitar('/api/categorias');
  },

  productos(categoriaId?: number): Promise<Producto[]> {
    return solicitar(`/api/productos${consulta({ categoriaId })}`);
  },

  plantillas(): Promise<Plantilla[]> {
    return solicitar('/api/plantillas');
  },

  crearComanda(borrador: Borrador, clave: string): Promise<ComandaResumen> {
    return solicitar('/api/comandas', {
      method: 'POST',
      headers: { 'Idempotency-Key': clave },
      body: cuerpoCrearComanda(borrador, clave),
    });
  },

  pasarComandaCredito(id: string, clienteCreditoId: number): Promise<ComandaDetalle> {
    return solicitar(`/api/comandas/${encodeURIComponent(id)}/credito`, {
      method: 'PUT',
      body: JSON.stringify({ clienteCreditoId }),
    });
  },

  creditosClientes(activos = false): Promise<ClienteCredito[]> {
    return solicitar(`/api/creditos/clientes${consulta({ activos: activos ? 'true' : undefined })}`);
  },

  creditoCliente(id: number): Promise<ClienteCreditoDetalle> {
    return solicitar(`/api/creditos/clientes/${id}`);
  },

  registrarAbono(
    clienteId: number,
    datos: { montoCentavos: number; nota: string; claveIdempotencia?: string },
    clave: string,
  ): Promise<AbonoCreditoRespuesta> {
    return solicitar(`/api/creditos/clientes/${clienteId}/abonos`, {
      method: 'POST',
      headers: { 'Idempotency-Key': clave },
      body: JSON.stringify({
        claveIdempotencia: datos.claveIdempotencia ?? clave,
        montoCentavos: datos.montoCentavos,
        nota: datos.nota,
      }),
    });
  },

  imprimirComprobanteCredito(clienteId: number): Promise<ComprobanteCreditoRespuesta> {
    return solicitar(`/api/creditos/clientes/${clienteId}/imprimir`, { method: 'POST' });
  },

  adminCreditosClientes(token: string): Promise<ClienteCredito[]> {
    return solicitar('/api/admin/creditos/clientes', { tokenAdmin: token });
  },

  adminCrearClienteCredito(token: string, datos: GuardarClienteCredito): Promise<ClienteCredito> {
    return solicitar('/api/admin/creditos/clientes', {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminActualizarClienteCredito(
    token: string,
    id: number,
    datos: GuardarClienteCredito,
  ): Promise<ClienteCredito> {
    return solicitar(`/api/admin/creditos/clientes/${id}`, {
      method: 'PUT',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminAnularAbono(
    token: string,
    abonoId: string,
    motivo: string,
  ): Promise<AbonoCreditoRespuesta> {
    return solicitar(`/api/admin/creditos/abonos/${encodeURIComponent(abonoId)}/anular`, {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify({ motivo }),
    });
  },

  gastosDia(fecha?: string): Promise<GastosDia> {
    return solicitar(`/api/gastos${consulta({ fecha })}`);
  },

  crearGasto(
    datos: { concepto: string; montoCentavos: number; claveIdempotencia?: string },
    clave?: string,
  ): Promise<GastoMiscelaneo> {
    const claveEfectiva = clave ?? datos.claveIdempotencia ?? '';
    return solicitar('/api/gastos', {
      method: 'POST',
      headers: claveEfectiva ? { 'Idempotency-Key': claveEfectiva } : {},
      body: JSON.stringify({
        claveIdempotencia: datos.claveIdempotencia ?? claveEfectiva,
        concepto: datos.concepto,
        montoCentavos: datos.montoCentavos,
      }),
    });
  },

  adminAnularGasto(token: string, gastoId: string, motivo: string): Promise<GastoMiscelaneo> {
    return solicitar(`/api/admin/gastos/${encodeURIComponent(gastoId)}/anular`, {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify({ motivo }),
    });
  },

  crearAdicion(
    comandaId: string,
    lineas: readonly LineaCarrito[],
    clave: string,
  ): Promise<AdicionRespuesta> {
    return solicitar(`/api/comandas/${encodeURIComponent(comandaId)}/adiciones`, {
      method: 'POST',
      headers: { 'Idempotency-Key': clave },
      body: JSON.stringify({
        claveIdempotencia: clave,
        lineas: lineas.map((linea) => ({
          productoId: linea.productoId,
          cantidad: linea.cantidad,
          observaciones: linea.observaciones.trim() || null,
        })),
      }),
    });
  },

  comandas(parametros: {
    fecha?: string;
    estadoPago?: string;
    q?: string;
    pagina?: number;
  }): Promise<ListaComandas> {
    return solicitar(`/api/comandas${consulta(parametros)}`);
  },

  comanda(id: string): Promise<ComandaDetalle> {
    return solicitar(`/api/comandas/${encodeURIComponent(id)}`);
  },

  comandaPorNumero(fecha: string, numero: number): Promise<ComandaDetalle> {
    return solicitar(`/api/comandas/por-numero/${encodeURIComponent(fecha)}/${numero}`);
  },

  marcarPagada(id: string): Promise<ComandaDetalle> {
    return solicitar(`/api/comandas/${encodeURIComponent(id)}/pago`, { method: 'PUT' });
  },

  impresionComanda(id: string): Promise<{ comandaId: string; trabajos: unknown[] }> {
    return solicitar(`/api/impresion/comanda/${encodeURIComponent(id)}`);
  },

  reimprimir(id: string): Promise<EntradaTrabajoImpresion> {
    return solicitar(`/api/impresion/comanda/${encodeURIComponent(id)}/reimprimir`, {
      method: 'POST',
    });
  },

  vistaPreviaComanda(id: string): Promise<TicketPreview> {
    return solicitar(`/api/impresion/comanda/${encodeURIComponent(id)}/vista-previa`);
  },

  vistaPreviaReporte(fecha: string): Promise<TicketPreview> {
    return solicitar(`/api/impresion/reporte/${encodeURIComponent(fecha)}/vista-previa`);
  },

  reporteVentas(fecha: string): Promise<ReporteDiario> {
    return solicitar(`/api/reportes/ventas-diarias${consulta({ fecha })}`);
  },

  imprimirReporte(fecha: string): Promise<RespuestaReporteImpresion> {
    return solicitar(`/api/reportes/ventas-diarias/imprimir${consulta({ fecha })}`, {
      method: 'POST',
    });
  },

  adminLogin(pin: string): Promise<LoginAdminRespuesta> {
    return solicitar('/api/admin/login', {
      method: 'POST',
      body: JSON.stringify({ pin }),
    });
  },

  adminLogout(token: string): Promise<void> {
    return solicitar('/api/admin/logout', { method: 'POST', tokenAdmin: token });
  },

  adminEstado(token: string): Promise<EstadoAdmin> {
    return solicitar('/api/admin/estado', { tokenAdmin: token });
  },

  adminCategorias(token: string): Promise<Categoria[]> {
    return solicitar('/api/admin/categorias', { tokenAdmin: token });
  },

  adminCrearCategoria(token: string, datos: GuardarCategoria): Promise<Categoria> {
    return solicitar('/api/admin/categorias', {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminActualizarCategoria(token: string, id: number, datos: GuardarCategoria): Promise<Categoria> {
    return solicitar(`/api/admin/categorias/${id}`, {
      method: 'PUT',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminEliminarCategoria(token: string, id: number): Promise<void> {
    return solicitar(`/api/admin/categorias/${id}`, {
      method: 'DELETE',
      tokenAdmin: token,
    });
  },

  adminProductos(token: string): Promise<Producto[]> {
    return solicitar('/api/admin/productos', { tokenAdmin: token });
  },

  adminCrearProducto(token: string, datos: GuardarProducto): Promise<Producto> {
    return solicitar('/api/admin/productos', {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminActualizarProducto(token: string, id: number, datos: GuardarProducto): Promise<Producto> {
    return solicitar(`/api/admin/productos/${id}`, {
      method: 'PUT',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminSubirImagenProducto(token: string, id: number, file: File): Promise<Producto> {
    return solicitar(`/api/admin/productos/${id}/imagen`, {
      method: 'POST',
      tokenAdmin: token,
      headers: { 'Content-Type': file.type },
      body: file,
    });
  },

  adminEliminarImagenProducto(token: string, id: number): Promise<Producto> {
    return solicitar(`/api/admin/productos/${id}/imagen`, {
      method: 'DELETE',
      tokenAdmin: token,
    });
  },

  adminPlantillas(token: string): Promise<Plantilla[]> {
    return solicitar('/api/admin/plantillas', { tokenAdmin: token });
  },

  adminCrearPlantilla(token: string, datos: GuardarPlantilla): Promise<Plantilla> {
    return solicitar('/api/admin/plantillas', {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminActualizarPlantilla(token: string, id: number, datos: GuardarPlantilla): Promise<Plantilla> {
    return solicitar(`/api/admin/plantillas/${id}`, {
      method: 'PUT',
      tokenAdmin: token,
      body: JSON.stringify(datos),
    });
  },

  adminEliminarPlantilla(token: string, id: number): Promise<void> {
    return solicitar(`/api/admin/plantillas/${id}`, {
      method: 'DELETE',
      tokenAdmin: token,
    });
  },

  adminPruebaImpresion(token: string, tipo = 'ticket'): Promise<PruebaEnviada> {
    return solicitar('/api/admin/impresion/prueba', {
      method: 'POST',
      tokenAdmin: token,
      body: JSON.stringify({ tipo }),
    });
  },

  adminPruebaEstado(token: string, idPrueba: string): Promise<PruebaAdminEstado> {
    return solicitar(`/api/admin/impresion/prueba/${encodeURIComponent(idPrueba)}`, {
      tokenAdmin: token,
    });
  },

  adminRespaldo(token: string): Promise<RespaldoAdmin> {
    return solicitar('/api/admin/respaldo', {
      method: 'POST',
      tokenAdmin: token,
    });
  },
};
