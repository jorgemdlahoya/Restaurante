// Regla de selección de un grupo de modificadores (feature 009): textos y validación del cliente,
// con los mismos límites y mensajes que el servidor (`ReglaSeleccion`).

export const TOPE_SELECCIONES = 10;

export function textoRegla(minimo: number, maximo: number): string {
  if (minimo === maximo) return `Elige ${maximo}`;
  if (minimo === 0) return `Hasta ${maximo}`;
  return `Elige ${minimo} a ${maximo}`;
}

export function tipoGrupo(minimo: number): 'Obligatorio' | 'Opcional' {
  return minimo > 0 ? 'Obligatorio' : 'Opcional';
}

function leerEntero(texto: string): number | null | undefined {
  const limpio = texto.trim();
  if (limpio === '') return undefined;
  return /^-?\d+$/.test(limpio) ? Number(limpio) : null;
}

export type ErroresRegla = { minimo?: string; maximo?: string };

/** Valida el texto escrito; devuelve los errores por campo (vacío si es válido). */
export function erroresRegla(minimo: string, maximo: string): ErroresRegla {
  const errores: ErroresRegla = {};
  const min = leerEntero(minimo);
  const max = leerEntero(maximo);

  if (min === undefined) errores.minimo = 'El mínimo es obligatorio';
  else if (min === null || min < 0 || min > TOPE_SELECCIONES) errores.minimo = 'El mínimo debe estar entre 0 y 10';

  if (max === undefined) errores.maximo = 'El máximo es obligatorio';
  else if (max === null || max < 1 || max > TOPE_SELECCIONES) errores.maximo = 'El máximo debe estar entre 1 y 10';

  if (!errores.minimo && !errores.maximo && (min as number) > (max as number)) {
    errores.minimo = 'El mínimo no puede ser mayor que el máximo';
  }
  return errores;
}

/** Aviso de edición de un grupo en uso (RF-20). */
export function avisoUso(platillos: number): string {
  return platillos === 1
    ? 'Este grupo lo usa 1 platillo: el cambio aplica a todos.'
    : `Este grupo lo usan ${platillos} platillos: el cambio aplica a todos.`;
}
