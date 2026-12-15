export const MAX_CANTIDAD_PLATOS = 50;
export const CARGO_EMPAQUE_POR_PLATO_CENTAVOS = 500;

export function normalizarCantidadPlatos(valor: number): number {
  if (!Number.isFinite(valor)) {
    return 1;
  }

  return Math.min(MAX_CANTIDAD_PLATOS, Math.max(1, Math.trunc(valor)));
}
