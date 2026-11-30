import type { DisponibilidadCategoria } from './api';

// Búsqueda de platillos en la pantalla de agotados (010/RF-12): sin distinguir mayúsculas ni acentos.

export function normalizar(texto: string): string {
  return texto.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
}

/** Conserva sólo las categorías con algún platillo cuyo nombre contiene el texto; vacío = todo. */
export function filtrarPorNombre(categorias: DisponibilidadCategoria[], texto: string): DisponibilidadCategoria[] {
  const buscado = normalizar(texto);
  if (buscado === '') return categorias;
  return categorias
    .map((c) => ({ ...c, platillos: c.platillos.filter((p) => normalizar(p.nombre).includes(buscado)) }))
    .filter((c) => c.platillos.length > 0);
}
