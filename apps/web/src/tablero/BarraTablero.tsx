import type { ReactNode } from 'react';
import estilos from './BarraTablero.module.css';
import { AVISO_SIN_CONEXION } from './presentacion';

type Props = {
  titulo: string;
  /** Selector de sucursal (o nada con una sola sucursal). */
  selector?: ReactNode;
  sonidoActivado: boolean;
  onAlternarSonido: () => void;
  conectado: boolean;
};

/** Encabezado del tablero: título, selector, botón de sonido (RF-22) y aviso de conexión (RF-21). */
export function BarraTablero({ titulo, selector, sonidoActivado, onAlternarSonido, conectado }: Props) {
  return (
    <header className={estilos.barra}>
      <div className={estilos.fila}>
        <h1 className={estilos.titulo}>{titulo}</h1>
        {selector}
        <button type="button" className={estilos.sonido} aria-pressed={sonidoActivado} onClick={onAlternarSonido}>
          {sonidoActivado ? 'Silenciar' : 'Activar sonido'}
        </button>
      </div>
      {!conectado && (
        <p role="status" className={estilos.aviso}>
          {AVISO_SIN_CONEXION}
        </p>
      )}
    </header>
  );
}
