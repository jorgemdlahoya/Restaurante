import { useId, useState, type FormEvent } from 'react';
import type { GrupoModificadores, GruposDePlatillo } from './apiModificadores';
import estilos from './AgregarGrupo.module.css';

/** Destino de un vínculo: todo el platillo o una variante. */
export type DestinoGrupo = { tipo: 'platillo' } | { tipo: 'variante'; varianteId: string };

const VALOR_PLATILLO = 'platillo';

type Props = {
  grupos: GrupoModificadores[];
  gruposDePlatillo: GruposDePlatillo;
  onVincular(destino: DestinoGrupo, grupoId: string): void;
  ocupado?: boolean;
};

/** Grupos que se pueden agregar a un destino: ni los que ya están ahí ni, en una variante, los del platillo. */
export function gruposDisponibles(
  grupos: GrupoModificadores[],
  gruposDePlatillo: GruposDePlatillo,
  destino: string,
): GrupoModificadores[] {
  const delPlatillo = new Set(gruposDePlatillo.platillo.map((g) => g.id));
  if (destino === VALOR_PLATILLO) return grupos.filter((g) => !delPlatillo.has(g.id));
  const deVariante = new Set(gruposDePlatillo.variantes.find((v) => v.varianteId === destino)?.grupos.map((g) => g.id));
  return grupos.filter((g) => !delPlatillo.has(g.id) && !deVariante.has(g.id));
}

/** Selector "Agregar grupo" de la pantalla de modificadores de un platillo (009/RF-23). */
export function AgregarGrupo({ grupos, gruposDePlatillo, onVincular, ocupado = false }: Props) {
  const idDestino = useId();
  const idGrupo = useId();
  const [destino, setDestino] = useState(VALOR_PLATILLO);
  const [elegido, setElegido] = useState('');
  const disponibles = gruposDisponibles(grupos, gruposDePlatillo, destino);
  // Si el grupo elegido deja de estar disponible (otro destino, ya vinculado), se toma el primero.
  const grupoId = disponibles.some((g) => g.id === elegido) ? elegido : (disponibles[0]?.id ?? '');

  function enviar(evento: FormEvent) {
    evento.preventDefault();
    if (!grupoId) return;
    onVincular(destino === VALOR_PLATILLO ? { tipo: 'platillo' } : { tipo: 'variante', varianteId: destino }, grupoId);
  }

  return (
    <form className={estilos.formulario} aria-label="Agregar grupo" onSubmit={enviar}>
      <div className={estilos.campo}>
        <label htmlFor={idDestino}>Aplicar a</label>
        <select id={idDestino} value={destino} onChange={(e) => setDestino(e.target.value)}>
          <option value={VALOR_PLATILLO}>Todo el platillo</option>
          {gruposDePlatillo.variantes.map((v) => (
            <option key={v.varianteId} value={v.varianteId}>
              {v.nombre}
            </option>
          ))}
        </select>
      </div>
      <div className={estilos.campo}>
        <label htmlFor={idGrupo}>Grupo</label>
        <select id={idGrupo} value={grupoId} onChange={(e) => setElegido(e.target.value)} disabled={disponibles.length === 0}>
          {disponibles.map((g) => (
            <option key={g.id} value={g.id}>
              {g.nombre}
            </option>
          ))}
        </select>
      </div>
      <button type="submit" className={estilos.principal} disabled={ocupado || !grupoId}>
        Agregar grupo
      </button>
    </form>
  );
}
