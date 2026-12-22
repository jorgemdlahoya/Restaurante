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
  /** Reimpresión aceptada para este pedido (030/RF-12). */
  aviso?: string;
  onAccion: (accion: AccionCocina) => void;
  /** Reimprime la comanda de Cocina, sin preguntar la estación (030/RF-17). */
  onReimprimir: () => void;
};

/** Tarjeta de un pedido en la vista Cocina (RF-04, RF-09; 030/RF-12, RF-14, RF-17). */
export function TarjetaCocina({ pedido, zonaHoraria, ahora, ocupado, error, aviso, onAccion, onReimprimir }: Props) {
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
      {aviso && (
        <p role="status" className={estilos.aviso}>
          {aviso}
        </p>
      )}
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
      <button type="button" className={estilos.reimprimir} disabled={ocupado} onClick={onReimprimir}>
        Reimprimir
      </button>
    </article>
  );
}
