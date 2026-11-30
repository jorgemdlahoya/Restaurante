import { useId } from 'react';
import type { Disponibilidad, DisponibilidadCategoria, DisponibilidadPlatillo, DisponibilidadVariante } from './api';
import estilos from './ListaDisponibilidad.module.css';

export const AVISO_SIN_PLATILLOS = 'No hay platillos a la venta en esta sucursal.';

type Props = {
  disponibilidad: Disponibilidad;
  /** `false` para el cajero (010/RF-13): sólo ve los estados. */
  puedeCambiar: boolean;
  onCambiarPlatillo?(platillo: DisponibilidadPlatillo, agotado: boolean): void;
  onCambiarVariante?(variante: DisponibilidadVariante, agotada: boolean): void;
  ocupado?: boolean;
};

/** Menú a la venta de una sucursal con su estado de agotado (010/RF-10). */
export function ListaDisponibilidad({ disponibilidad, puedeCambiar, onCambiarPlatillo, onCambiarVariante, ocupado = false }: Props) {
  if (disponibilidad.categorias.length === 0) return <p>{AVISO_SIN_PLATILLOS}</p>;
  return (
    <>
      {disponibilidad.categorias.map((c) => (
        <Categoria
          key={c.id}
          categoria={c}
          puedeCambiar={puedeCambiar}
          onCambiarPlatillo={onCambiarPlatillo}
          onCambiarVariante={onCambiarVariante}
          ocupado={ocupado}
        />
      ))}
    </>
  );
}

function Categoria({
  categoria,
  puedeCambiar,
  onCambiarPlatillo,
  onCambiarVariante,
  ocupado = false,
}: Omit<Props, 'disponibilidad'> & { categoria: DisponibilidadCategoria }) {
  const id = useId();
  return (
    <section className={estilos.categoria} aria-labelledby={id}>
      <h2 id={id} className={estilos.subtitulo}>
        {categoria.nombre}
      </h2>
      {/* Lista plana: cada fila (platillo o variante) es su propio elemento, nombrado para encontrarlo rápido. */}
      <ul className={estilos.lista}>
        {categoria.platillos.flatMap((p) => [
          <li key={p.id} aria-label={p.nombre} className={estilos.platillo}>
            <span className={estilos.nombre}>{p.nombre}</span>
            {p.agotado && <span className={estilos.agotado}>Agotado</span>}
            {puedeCambiar && (
              <Alternar agotado={p.agotado} ocupado={ocupado} onClick={() => onCambiarPlatillo?.(p, !p.agotado)} />
            )}
          </li>,
          ...p.variantes.map((v) => (
            <li key={v.id} aria-label={`${p.nombre} · ${v.nombre}`} className={estilos.variante}>
              <span className={estilos.nombre}>{v.nombre}</span>
              {p.agotado ? (
                <span className={estilos.porPlatillo}>Agotado por el platillo</span>
              ) : (
                <>
                  {v.agotada && <span className={estilos.agotado}>Agotado</span>}
                  {puedeCambiar && (
                    <Alternar agotado={v.agotada} ocupado={ocupado} onClick={() => onCambiarVariante?.(v, !v.agotada)} />
                  )}
                </>
              )}
            </li>
          )),
        ])}
      </ul>
    </section>
  );
}

/** "Agotado" marca como agotado lo disponible; "Disponible" lo vuelve a ofrecer. */
function Alternar({ agotado, ocupado, onClick }: { agotado: boolean; ocupado: boolean; onClick(): void }) {
  return (
    <button type="button" className={agotado ? estilos.disponible : estilos.agotar} disabled={ocupado} onClick={onClick}>
      {agotado ? 'Disponible' : 'Agotado'}
    </button>
  );
}
