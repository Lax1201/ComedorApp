import { describe, expect, it } from 'vitest';
import {
  claseImpresion,
  descripcionImpresion,
  estadoImpresionFinal,
  etiquetaImpresion,
  etiquetaPago,
  etiquetaTipo,
  etiquetaTrabajoImpresion,
  formatearCordobas,
  formatearFechaOperativa,
  textoAdvertenciaReimpresion,
} from './format';

describe('formato', () => {
  it('formatea córdobas con dos decimales', () => {
    expect(formatearCordobas(12000)).toBe('C$ 120.00');
    expect(formatearCordobas(5)).toBe('C$ 0.05');
  });

  it('formatea la fecha operativa sin desfase de zona', () => {
    expect(formatearFechaOperativa('2026-12-07')).toBe('07/12/2026');
  });

  it('etiqueta tipos y pagos', () => {
    expect(etiquetaTipo('PARA_AQUI')).toBe('PARA AQUÍ');
    expect(etiquetaTipo('PARA_LLEVAR')).toBe('PARA LLEVAR');
    expect(etiquetaPago('SIN_PAGAR')).toBe('SIN PAGAR');
    expect(etiquetaPago('A_CREDITO')).toBe('CRÉDITO');
    expect(etiquetaPago('PAGADA')).toBe('PAGADA');
  });

  it('nunca presenta ENVIADO como impreso', () => {
    expect(etiquetaImpresion('ENVIADO')).toContain('sin confirmar');
    expect(descripcionImpresion('ENVIADO')).toContain('no confirma');
    expect(etiquetaImpresion('VERIFICADO')).toContain('Impresa');
  });

  it('identifica estados finales y clases visuales', () => {
    expect(estadoImpresionFinal('VERIFICADO')).toBe(true);
    expect(estadoImpresionFinal('ERROR')).toBe(true);
    expect(estadoImpresionFinal('RESULTADO_INCIERTO')).toBe(true);
    expect(estadoImpresionFinal('ENVIADO')).toBe(false);
    expect(claseImpresion('RESULTADO_INCIERTO')).toBe('estado-incierto');
  });

  it('advierte antes de reimprimir un resultado incierto', () => {
    const aviso = textoAdvertenciaReimpresion('RESULTADO_INCIERTO');
    expect(aviso).toContain('Puede que ya se haya impreso');
    expect(textoAdvertenciaReimpresion('VERIFICADO')).toContain('reimpresión identificada');
    expect(etiquetaTrabajoImpresion('REIMPRESION')).toBe('Reimpresión');
    expect(etiquetaTrabajoImpresion('ADICION')).toBe('Adición');
    expect(etiquetaTrabajoImpresion('COMPROBANTE_CREDITO')).toBe('Comprobante de crédito');
  });
});
