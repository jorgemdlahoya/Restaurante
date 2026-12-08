import type { MenuPublico, PlatilloPublico } from './apiMenu';
import type { CambioPedido } from './apiPedidos';
import { precioUnitarioCentavos, seleccionValida, textoConfiguracion } from './seleccion';

/** Una línea guardada: variante + opciones elegidas (ordenadas) + cantidad (1–99). */
export type LineaCarrito = { varianteId: string; opcionIds: string[]; cantidad: number };

/** Una línea cruzada con el menú vigente. Un platillo `simple` lleva `opcionIds` vacío. */
export type LineaPedido = LineaCarrito & {
  clave: string;
  platilloId: string;
  nombre: string;
  configuracion: string;
  precioUnitarioCentavos: number;
};

export const MAXIMO_POR_LINEA = 99;

type Configurable = Extract<PlatilloPublico, { tipo: 'configurable' }>;

function claveAlmacen(slug: string, sucursal: string) {
  return `carrito:${slug}:${sucursal}`;
}

function cantidadValida(valor: unknown): valor is number {
  return typeof valor === 'number' && Number.isInteger(valor) && valor >= 1 && valor <= MAXIMO_POR_LINEA;
}

const ordenadas = (opcionIds: string[]) => [...opcionIds].sort();

/** Identifica una configuración: la misma variante con las mismas opciones es la misma línea. */
export function claveLinea(varianteId: string, opcionIds: string[]): string {
  return `${varianteId}|${ordenadas(opcionIds).join(',')}`;
}

function lineaDeDato(dato: unknown): LineaCarrito | null {
  if (dato === null || typeof dato !== 'object') return null;
  const { varianteId, opcionIds, cantidad } = dato as Record<string, unknown>;
  if (typeof varianteId !== 'string' || varianteId === '' || !cantidadValida(cantidad)) return null;
  if (!Array.isArray(opcionIds) || !opcionIds.every((id) => typeof id === 'string')) return null;
  return { varianteId, opcionIds: ordenadas(opcionIds as string[]), cantidad };
}

function lineasDeDato(dato: unknown): LineaCarrito[] {
  if (dato === null || typeof dato !== 'object' || Array.isArray(dato)) return [];
  const registro = dato as Record<string, unknown>;
  // Formato v2; si no, el de la 012 `{ varianteId: cantidad }` (líneas sin opciones).
  const crudas: unknown[] =
    registro.v === 2
      ? Array.isArray(registro.lineas)
        ? registro.lineas
        : []
      : Object.entries(registro).map(([varianteId, cantidad]) => ({ varianteId, opcionIds: [], cantidad }));
  const vistas = new Set<string>();
  const lineas: LineaCarrito[] = [];
  for (const cruda of crudas) {
    const linea = lineaDeDato(cruda);
    if (!linea) continue;
    const clave = claveLinea(linea.varianteId, linea.opcionIds);
    if (vistas.has(clave)) continue;
    vistas.add(clave);
    lineas.push(linea);
  }
  return lineas;
}

/** Lee el carrito de la sucursal; JSON roto o líneas inválidas se ignoran y un storage que falla da `[]`. */
export function leerCarrito(slug: string, sucursal: string): LineaCarrito[] {
  try {
    const texto = sessionStorage.getItem(claveAlmacen(slug, sucursal));
    return texto ? lineasDeDato(JSON.parse(texto)) : [];
  } catch {
    return [];
  }
}

export function guardarCarrito(slug: string, sucursal: string, lineas: LineaCarrito[]): void {
  try {
    if (lineas.length === 0) {
      sessionStorage.removeItem(claveAlmacen(slug, sucursal));
    } else {
      const guardadas = lineas.map((l) => ({
        varianteId: l.varianteId,
        opcionIds: ordenadas(l.opcionIds),
        cantidad: l.cantidad,
      }));
      sessionStorage.setItem(claveAlmacen(slug, sucursal), JSON.stringify({ v: 2, lineas: guardadas }));
    }
  } catch {
    // Sin storage disponible el carrito vive sólo en memoria.
  }
}

/** Suma la línea a la de la misma configuración (tope 99) o añade otra; `recortada` avisa del tope. */
export function agregarLinea(
  lineas: LineaCarrito[],
  linea: LineaCarrito,
): { lineas: LineaCarrito[]; recortada: boolean } {
  const opcionIds = ordenadas(linea.opcionIds);
  const clave = claveLinea(linea.varianteId, opcionIds);
  const actual = lineas.find((l) => claveLinea(l.varianteId, l.opcionIds) === clave);
  const suma = (actual?.cantidad ?? 0) + linea.cantidad;
  const cantidad = Math.min(MAXIMO_POR_LINEA, suma);
  const nueva = { varianteId: linea.varianteId, opcionIds, cantidad };
  return {
    lineas: actual
      ? lineas.map((l) => (l === actual ? nueva : l))
      : [...lineas, nueva],
    recortada: suma > MAXIMO_POR_LINEA,
  };
}

/** Devuelve las líneas con la cantidad de `clave` recortada a 0–99; 0 quita la línea. */
export function cambiarCantidadLinea(lineas: LineaCarrito[], clave: string, cantidad: number): LineaCarrito[] {
  const entera = Number.isFinite(cantidad) ? Math.trunc(cantidad) : 0;
  const acotada = Math.min(MAXIMO_POR_LINEA, Math.max(0, entera));
  return lineas.flatMap((l) => {
    if (claveLinea(l.varianteId, l.opcionIds) !== clave) return [l];
    return acotada === 0 ? [] : [{ ...l, cantidad: acotada }];
  });
}

export function quitarLinea(lineas: LineaCarrito[], clave: string): LineaCarrito[] {
  return lineas.filter((l) => claveLinea(l.varianteId, l.opcionIds) !== clave);
}

type Oferta = { platillo: PlatilloPublico; orden: number };

/**
 * Cruza las líneas con el menú vigente, en el orden del menú: quita las de variantes no ofrecidas,
 * las de un simple con opciones y las de selecciones que ya no cumplen las reglas de sus grupos.
 */
export function conciliar(
  lineas: LineaCarrito[],
  menu: MenuPublico,
): { lineas: LineaPedido[]; quitadas: number } {
  const ofertas = new Map<string, Oferta>();
  let orden = 0;
  for (const categoria of menu.categorias) {
    for (const platillo of categoria.platillos) {
      const o = { platillo, orden: orden++ };
      if (platillo.tipo === 'simple') ofertas.set(platillo.varianteId, o);
      // Un menú sin `variantes` (respuestas anteriores a la 013) no ofrece nada que configurar.
      else for (const v of platillo.variantes ?? []) ofertas.set(v.id, o);
    }
  }

  const vigentes: { pedido: LineaPedido; orden: number }[] = [];
  for (const linea of lineas) {
    const oferta = ofertas.get(linea.varianteId);
    if (!oferta) continue;
    const { platillo } = oferta;
    const base = { ...linea, opcionIds: ordenadas(linea.opcionIds), clave: claveLinea(linea.varianteId, linea.opcionIds) };
    if (platillo.tipo === 'simple') {
      if (linea.opcionIds.length > 0) continue;
      vigentes.push({
        orden: oferta.orden,
        pedido: {
          ...base,
          platilloId: platillo.id,
          nombre: platillo.nombre,
          configuracion: '',
          precioUnitarioCentavos: Math.round(platillo.precio * 100),
        },
      });
    } else {
      const configurable: Configurable = platillo;
      if (!seleccionValida(configurable, linea.varianteId, linea.opcionIds)) continue;
      vigentes.push({
        orden: oferta.orden,
        pedido: {
          ...base,
          platilloId: platillo.id,
          nombre: platillo.nombre,
          configuracion: textoConfiguracion(configurable, linea.varianteId, linea.opcionIds),
          precioUnitarioCentavos: precioUnitarioCentavos(configurable, linea.varianteId, linea.opcionIds),
        },
      });
    }
  }
  // Orden estable: el del menú y, dentro de un platillo, el del carrito.
  vigentes.sort((a, b) => a.orden - b.orden);
  return { lineas: vigentes.map((v) => v.pedido), quitadas: lineas.length - vigentes.length };
}

/**
 * Quita del carrito las líneas que el servidor marcó `quitada` (015/RF-15). `cambios[].indice` es la posición
 * en `enviadas`, las líneas tal como se mandaron; los cambios de precio no tocan el carrito.
 */
export function aplicarCambios(lineas: LineaCarrito[], enviadas: LineaPedido[], cambios: CambioPedido[]): LineaCarrito[] {
  const quitadas = new Set(
    cambios.filter((c) => c.tipo === 'quitada' && enviadas[c.indice]).map((c) => enviadas[c.indice].clave),
  );
  return lineas.filter((l) => !quitadas.has(claveLinea(l.varianteId, l.opcionIds)));
}

/** Unidades de un platillo en el pedido, sumando todas sus configuraciones. */
export function cantidadDePlatillo(lineas: LineaPedido[], platilloId: string): number {
  return lineas.filter((l) => l.platilloId === platilloId).reduce((suma, l) => suma + l.cantidad, 0);
}

export function totalEnCentavos(lineas: LineaPedido[]): number {
  return lineas.reduce((suma, l) => suma + l.precioUnitarioCentavos * l.cantidad, 0);
}

export function contarArticulos(lineas: LineaPedido[]): number {
  return lineas.reduce((suma, l) => suma + l.cantidad, 0);
}

export function textoArticulos(n: number): string {
  return n === 1 ? '1 artículo' : `${n} artículos`;
}
