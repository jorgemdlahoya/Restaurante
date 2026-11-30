import { formatearPrecio } from './precio';

/**
 * 011/RF-15: aviso de un grupo incompleto. Pide al menos una opción aunque el mínimo sea 0 (N = máx(mínimo, 1)) y
 * usa el singular con una sola opción activa.
 */
export function avisoIncompleto(minimo: number, activas: number): string {
  const pedidas = Math.max(minimo, 1);
  const tiene = activas === 1 ? '1 opción activa' : `${activas} opciones activas`;
  return `Este grupo pide elegir ${pedidas} y sólo tiene ${tiene}: no se muestra a los clientes.`;
}

/** 011/RF-15: `Sin costo` para 0; el resto con el formato de pesos (`$10.50`). */
export function formatearCostoExtra(precio: number): string {
  return precio === 0 ? 'Sin costo' : formatearPrecio(precio);
}
