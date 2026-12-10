import { useId } from 'react';
import type { SucursalDeSesion } from '../sesion/miSesion';
import estilos from './SelectorSucursalTablero.module.css';

type Props = {
  sucursales: SucursalDeSesion[];
  valor: string | undefined;
  onCambiar: (slug: string) => void;
};

/** Selector de sucursal del tablero (RF-05): sólo aparece con más de una sucursal. */
export function SelectorSucursalTablero({ sucursales, valor, onCambiar }: Props) {
  const id = useId();
  if (sucursales.length < 2) return null;
  return (
    <div className={estilos.selector}>
      <label htmlFor={id}>Sucursal</label>
      <select id={id} value={valor} onChange={(e) => onCambiar(e.target.value)}>
        {sucursales.map((s) => (
          <option key={s.slug} value={s.slug}>
            {s.nombre}
          </option>
        ))}
      </select>
    </div>
  );
}
