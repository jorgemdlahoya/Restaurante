export const MENSAJE_PRECIO = 'El precio debe ser un número de 0 a 99,999.99 con hasta 2 decimales';

/** Lee un precio de 0 a 99,999.99 con hasta 2 decimales; cualquier otro texto da `null` (nunca se redondea). */
export function leerPrecio(texto: string): number | null {
  const limpio = texto.trim();
  return /^\d{1,5}(\.\d{1,2})?$/.test(limpio) ? Number(limpio) : null;
}

const formato = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

/** `1234.5` → `$1,234.50`. */
export function formatearPrecio(precio: number): string {
  return formato.format(precio).replace(/\s/g, '');
}
