import type {
  Borrador,
  Categoria,
  ComandaDetalle,
  ComandaResumen,
  EstadoImpresionRespuesta,
  ListaComandas,
  Plantilla,
  Producto,
  ProblemaDetalle,
  ReporteDiario,
  RespuestaReporteImpresion,
  SaludGeneral,
  EntradaTrabajoImpresion,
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
    observacionesGenerales: borrador.observacionesGenerales.trim() || null,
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

  reporteVentas(fecha: string): Promise<ReporteDiario> {
    return solicitar(`/api/reportes/ventas-diarias${consulta({ fecha })}`);
  },

  imprimirReporte(fecha: string): Promise<RespuestaReporteImpresion> {
    return solicitar(`/api/reportes/ventas-diarias/imprimir${consulta({ fecha })}`, {
      method: 'POST',
    });
  },
};
