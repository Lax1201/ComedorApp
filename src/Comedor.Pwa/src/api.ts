import type {
  AdicionRespuesta,
  Borrador,
  Categoria,
  ComandaDetalle,
  ComandaResumen,
  EstadoAdmin,
  EstadoImpresionRespuesta,
  GuardarCategoria,
  GuardarPlantilla,
  GuardarProducto,
  LineaCarrito,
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
