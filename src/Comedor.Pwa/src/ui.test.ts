import { describe, expect, it } from 'vitest';
import { badgeImpresion, badgePago } from './ui';

describe('badges', () => {
  it('usa rojo sólido para comandas sin pagar y gris para impresión pendiente', () => {
    const sinPagar = badgePago('SIN_PAGAR');
    expect(sinPagar).toContain('estado-sin-pagar');
    expect(sinPagar).not.toContain('estado-pendiente');
    expect(badgePago('PAGADA')).toContain('estado-verificado');
    expect(badgePago('A_CREDITO')).toContain('estado-credito');
    expect(badgeImpresion('PENDIENTE')).toContain('estado-pendiente');
  });
});
