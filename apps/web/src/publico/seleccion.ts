import { formatearPrecio } from '../menu/precio';
import type { GrupoPublico, PlatilloPublico } from './apiMenu';

type Configurable = Extract<PlatilloPublico, { tipo: 'configurable' }>;

/** Grupos del platillo y luego los de la variante; si un grupo se repite sólo cuenta el del platillo. */
export function gruposQueAplican(p: Configurable, varianteId: string): GrupoPublico[] {
  const propios = p.variantes.find((v) => v.id === varianteId)?.grupos ?? [];
  const vistos = new Set(p.grupos.map((g) => g.id));
  return [...p.grupos, ...propios.filter((g) => !vistos.has(g.id))];
}

function elegidasDelGrupo(grupo: GrupoPublico, opcionIds: string[]): number {
  return grupo.opciones.filter((o) => opcionIds.includes(o.id)).length;
}

/** Cuántas opciones faltan para llegar al mínimo del grupo. */
export function faltantes(grupo: GrupoPublico, opcionIds: string[]): number {
  return Math.max(0, grupo.minimo - elegidasDelGrupo(grupo, opcionIds));
}

/** Mínimo ≤ elegidas ≤ máximo en cada grupo que aplica, sin opciones ajenas ni repetidas. */
export function seleccionValida(p: Configurable, varianteId: string, opcionIds: string[]): boolean {
  const grupos = gruposQueAplican(p, varianteId);
  const propias = new Set(grupos.flatMap((g) => g.opciones.map((o) => o.id)));
  if (new Set(opcionIds).size !== opcionIds.length || opcionIds.some((id) => !propias.has(id))) return false;
  return grupos.every((g) => {
    const n = elegidasDelGrupo(g, opcionIds);
    return n >= g.minimo && n <= g.maximo;
  });
}

/** Precio de una unidad en centavos enteros: variante + extras de las opciones elegidas. */
export function precioUnitarioCentavos(p: Configurable, varianteId: string, opcionIds: string[]): number {
  const base = Math.round((p.variantes.find((v) => v.id === varianteId)?.precio ?? 0) * 100);
  const extras = gruposQueAplican(p, varianteId)
    .flatMap((g) => g.opciones)
    .filter((o) => opcionIds.includes(o.id))
    .reduce((suma, o) => suma + Math.round(o.precioExtra * 100), 0);
  return base + extras;
}

/** Conserva sólo las opciones de los grupos que siguen aplicando con la nueva variante. */
export function alCambiarVariante(p: Configurable, opcionIds: string[], nuevaVarianteId: string): string[] {
  const vigentes = new Set(gruposQueAplican(p, nuevaVarianteId).flatMap((g) => g.opciones.map((o) => o.id)));
  return opcionIds.filter((id) => vigentes.has(id));
}

/** `Variante · Grupo: Opción, Opción · Grupo: Opción`; la variante sólo si hay más de una ofrecida. */
export function textoConfiguracion(p: Configurable, varianteId: string, opcionIds: string[]): string {
  const partes: string[] = [];
  const variante = p.variantes.find((v) => v.id === varianteId);
  if (p.variantes.length > 1 && variante) partes.push(variante.nombre);
  for (const g of gruposQueAplican(p, varianteId)) {
    const nombres = g.opciones.filter((o) => opcionIds.includes(o.id)).map((o) => o.nombre);
    if (nombres.length > 0) partes.push(`${g.nombre}: ${nombres.join(', ')}`);
  }
  return partes.join(' · ');
}

/** `10` → `+$10.00`; sin costo extra, cadena vacía. */
export function textoCostoExtra(precioExtra: number): string {
  return precioExtra > 0 ? `+${formatearPrecio(precioExtra)}` : '';
}
