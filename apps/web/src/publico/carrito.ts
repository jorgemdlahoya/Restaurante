import type { MenuPublico } from './apiMenu';

/** varianteId → cantidad (entera, de 1 a 99). */
export type Carrito = Record<string, number>;

export type LineaPedido = { varianteId: string; nombre: string; precio: number; cantidad: number };

export const MAXIMO_POR_LINEA = 99;

function clave(slug: string, sucursal: string) {
  return `carrito:${slug}:${sucursal}`;
}

function cantidadValida(valor: unknown): valor is number {
  return typeof valor === 'number' && Number.isInteger(valor) && valor >= 1 && valor <= MAXIMO_POR_LINEA;
}

/** Lee el carrito de la sucursal; JSON roto o cantidades inválidas se ignoran y un storage que falla da `{}`. */
export function leerCarrito(slug: string, sucursal: string): Carrito {
  try {
    const texto = sessionStorage.getItem(clave(slug, sucursal));
    if (!texto) return {};
    const dato: unknown = JSON.parse(texto);
    if (dato === null || typeof dato !== 'object' || Array.isArray(dato)) return {};
    const carrito: Carrito = {};
    for (const [varianteId, cantidad] of Object.entries(dato)) {
      if (cantidadValida(cantidad)) carrito[varianteId] = cantidad;
    }
    return carrito;
  } catch {
    return {};
  }
}

export function guardarCarrito(slug: string, sucursal: string, carrito: Carrito): void {
  try {
    if (Object.keys(carrito).length === 0) sessionStorage.removeItem(clave(slug, sucursal));
    else sessionStorage.setItem(clave(slug, sucursal), JSON.stringify(carrito));
  } catch {
    // Sin storage disponible el carrito vive sólo en memoria.
  }
}

/** Devuelve un carrito nuevo con la cantidad recortada a 0–99; 0 quita la línea. */
export function cambiarCantidad(carrito: Carrito, varianteId: string, cantidad: number): Carrito {
  const entera = Number.isFinite(cantidad) ? Math.trunc(cantidad) : 0;
  const acotada = Math.min(MAXIMO_POR_LINEA, Math.max(0, entera));
  const { [varianteId]: _anterior, ...resto } = carrito;
  return acotada === 0 ? resto : { ...resto, [varianteId]: acotada };
}

/** Cruza el carrito con el menú vigente: sólo quedan platillos simples a la venta, en el orden del menú. */
export function conciliar(
  carrito: Carrito,
  menu: MenuPublico,
): { lineas: LineaPedido[]; quitadas: string[] } {
  const lineas: LineaPedido[] = [];
  const vigentes = new Set<string>();
  for (const categoria of menu.categorias) {
    for (const platillo of categoria.platillos) {
      if (platillo.tipo !== 'simple') continue;
      vigentes.add(platillo.varianteId);
      const cantidad = carrito[platillo.varianteId];
      if (cantidad) {
        lineas.push({ varianteId: platillo.varianteId, nombre: platillo.nombre, precio: platillo.precio, cantidad });
      }
    }
  }
  const quitadas = Object.keys(carrito).filter((id) => !vigentes.has(id));
  return { lineas, quitadas };
}

export function totalEnCentavos(lineas: LineaPedido[]): number {
  return lineas.reduce((suma, l) => suma + Math.round(l.precio * 100) * l.cantidad, 0);
}

export function contarArticulos(lineas: LineaPedido[]): number {
  return lineas.reduce((suma, l) => suma + l.cantidad, 0);
}

export function textoArticulos(n: number): string {
  return n === 1 ? '1 artículo' : `${n} artículos`;
}
