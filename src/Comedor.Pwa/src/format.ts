import type { EstadoImpresion, EstadoPago, TipoPedido } from './models';

export const ETIQUETAS_TIPO: Record<TipoPedido, string> = {
  PARA_AQUI: 'PARA AQUÍ',
  PARA_LLEVAR: 'PARA LLEVAR',
};

export const ETIQUETAS_PAGO: Record<EstadoPago, string> = {
  SIN_PAGAR: 'SIN PAGAR',
  A_CREDITO: 'CRÉDITO',
  PAGADA: 'PAGADA',
};

const ETIQUETAS_IMPRESION: Record<EstadoImpresion, string> = {
  PENDIENTE: 'En cola de impresión',
  EN_PROCESO: 'Enviando a impresora',
  ENVIADO: 'Enviada (sin confirmar impresión)',
  VERIFICADO: 'Impresa (sin errores detectables)',
  ERROR: 'Error de impresión',
  RESULTADO_INCIERTO: 'Resultado incierto: revisar',
};

const DESCRIPCIONES_IMPRESION: Record<EstadoImpresion, string> = {
  PENDIENTE: 'La comanda está registrada y espera su turno en la cola de impresión.',
  EN_PROCESO: 'La API está entregando la comanda al spooler de Windows.',
  ENVIADO:
    'El spooler aceptó el trabajo. Esto no confirma que el papel haya salido; no se muestra como impresa todavía.',
  VERIFICADO:
    'Se entregó a la impresora sin errores detectables. Revise el ticket físico si tiene dudas.',
  ERROR:
    'No se pudo imprimir con certeza. Revise la impresora y use la reimpresión manual si hace falta.',
  RESULTADO_INCIERTO:
    'Pudo haberse impreso o no. Revise el ticket físico antes de reimprimir. No se reenvía automáticamente.',
};

export function formatearCordobas(centavos: number): string {
  return `C$ ${(centavos / 100).toFixed(2)}`;
}

export function formatearFechaHora(iso: string | null | undefined): string {
  if (!iso) {
    return '—';
  }

  const fecha = new Date(iso);
  if (Number.isNaN(fecha.getTime())) {
    return '—';
  }

  return fecha.toLocaleString('es-NI', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

export function formatearFechaOperativa(fecha: string): string {
  const partes = fecha.split('-');
  if (partes.length !== 3) {
    return fecha;
  }

  return `${partes[2]}/${partes[1]}/${partes[0]}`;
}

export function etiquetaImpresion(estado: EstadoImpresion | string): string {
  return ETIQUETAS_IMPRESION[estado as EstadoImpresion] ?? String(estado);
}

export function descripcionImpresion(estado: EstadoImpresion | string): string {
  return DESCRIPCIONES_IMPRESION[estado as EstadoImpresion] ?? '';
}

export function claseImpresion(estado: EstadoImpresion | string): string {
  switch (estado) {
    case 'VERIFICADO':
      return 'estado-verificado';
    case 'ERROR':
      return 'estado-error';
    case 'RESULTADO_INCIERTO':
      return 'estado-incierto';
    case 'ENVIADO':
    case 'EN_PROCESO':
      return 'estado-proceso';
    default:
      return 'estado-pendiente';
  }
}

export function estadoImpresionFinal(estado: EstadoImpresion | string): boolean {
  return estado === 'VERIFICADO' || estado === 'ERROR' || estado === 'RESULTADO_INCIERTO';
}

export function etiquetaPago(estado: EstadoPago | string): string {
  return ETIQUETAS_PAGO[estado as EstadoPago] ?? String(estado);
}

export function etiquetaTipo(tipo: TipoPedido | string): string {
  return ETIQUETAS_TIPO[tipo as TipoPedido] ?? String(tipo);
}

export function textoAdvertenciaReimpresion(estado: EstadoImpresion | string): string {
  if (estado === 'RESULTADO_INCIERTO') {
    return 'Puede que ya se haya impreso. ¿Reimprimir de todas formas? Revise el ticket físico antes de aceptar.';
  }

  if (estado === 'VERIFICADO') {
    return 'Esta comanda ya figura impresa sin errores detectables. Se creará una reimpresión identificada. ¿Continuar?';
  }

  if (estado === 'ERROR') {
    return 'La impresión anterior no se confirmó. Se creará una reimpresión identificada. ¿Continuar?';
  }

  return 'Se enviará una reimpresión identificada a la impresora. ¿Continuar?';
}

export function etiquetaTrabajoImpresion(tipo: string): string {
  switch (tipo) {
    case 'ORIGINAL':
      return 'Original';
    case 'REIMPRESION':
      return 'Reimpresión';
    case 'ADICION':
      return 'Adición';
    case 'REPORTE_DIARIO':
      return 'Reporte diario';
    case 'COMPROBANTE_CREDITO':
      return 'Comprobante de crédito';
    default:
      return tipo;
  }
}
