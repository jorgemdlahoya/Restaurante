import { MAXIMO_POR_LINEA } from './carrito';
import estilos from './ControlCantidad.module.css';

type Props = {
  nombre: string;
  cantidad: number;
  deshabilitado?: boolean;
  onCambiar(cantidad: number): void;
};

/** Control − cantidad + de un platillo simple, de 0 a 99 (012/RF-11). */
export function ControlCantidad({ nombre, cantidad, deshabilitado = false, onCambiar }: Props) {
  return (
    <div className={estilos.control}>
      <button
        type="button"
        className={estilos.boton}
        aria-label={`Quitar uno de ${nombre}`}
        disabled={deshabilitado || cantidad <= 0}
        onClick={() => onCambiar(cantidad - 1)}
      >
        −
      </button>
      <span className={estilos.cantidad} aria-live="polite">
        {cantidad}
      </span>
      <button
        type="button"
        className={estilos.boton}
        aria-label={`Agregar uno de ${nombre}`}
        disabled={deshabilitado || cantidad >= MAXIMO_POR_LINEA}
        onClick={() => onCambiar(cantidad + 1)}
      >
        +
      </button>
    </div>
  );
}
