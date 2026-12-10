import type { PedidoCocina } from './apiTablero';
import { horaEnZona, minutosDesde, NOMBRES_CANAL, NOMBRES_ESTADO } from './presentacion';
import estilos from './TarjetaCocina.module.css';

export type AccionCocina = 'preparacion' | 'lista';

type Props = {
  pedido: PedidoCocina;
  zonaHoraria: string;
  /** Instante actual en ms (lo refresca la página cada 30 s). */
  ahora: number;
  ocupado: boolean;
  error?: string;
  onAccion: (accion: AccionCocina) => void;
};

/** Tarjeta de un pedido en la vista Cocina (RF-04, RF-09). */
export function TarjetaCocina({ pedido, zonaHoraria, ahora, ocupado, error, onAccion }: Props) {
  const nuevo = pedido.estado === 'Confirmada';
  return (
    <article aria-label={`Pedido #${pedido.numero}`} className={`${estilos.tarjeta} ${nuevo ? estilos.nuevo : ''}`}>
      <header className={estilos.cabecera}>
        <span className={estilos.numero}>#{pedido.numero}</span>
        <span className={estilos.estado}>{NOMBRES_ESTADO[pedido.estado]}</span>
      </header>
      <p className={estilos.datos}>
        <span>{horaEnZona(pedido.creadoEn, zonaHoraria)}</span>
        <span>{NOMBRES_CANAL[pedido.canal]}</span>
        <span>hace {minutosDesde(pedido.creadoEn, ahora)} min</span>
      </p>
      <ul className={estilos.lineas}>
        {pedido.lineas.map((linea, i) => (
          <li key={i}>
            <span className={estilos.linea}>
              {linea.cantidad} × {linea.nombrePlatillo} {linea.nombreVariante}
            </span>
            {linea.opciones.length > 0 && (
              <ul className={estilos.opciones}>
                {linea.opciones.map((o, j) => (
                  <li key={j}>
                    {o.nombreGrupo}: {o.nombreOpcion}
                  </li>
                ))}
              </ul>
            )}
          </li>
        ))}
      </ul>
      {error && (
        <p role="alert" className={estilos.error}>
          {error}
        </p>
      )}
      {nuevo && (
        <button type="button" className={estilos.accion} disabled={ocupado} onClick={() => onAccion('preparacion')}>
          Iniciar preparación
        </button>
      )}
      {pedido.estado === 'EnPreparacion' && (
        <button type="button" className={estilos.accion} disabled={ocupado} onClick={() => onAccion('lista')}>
          Lista
        </button>
      )}
    </article>
  );
}
