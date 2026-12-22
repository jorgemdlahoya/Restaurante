import { useCallback, useLayoutEffect, useRef, useState } from 'react';
import { formatearPrecio } from '../menu/precio';
import type { EstacionReimpresion, PedidoCaja as Pedido } from './apiTablero';
import { DialogoReimpresion, enfocarTarjeta } from './DialogoReimpresion';
import estilos from './PedidoCaja.module.css';
import { horaEnZona, NOMBRES_CANAL, NOMBRES_ESTADO } from './presentacion';

export const AVISO_COBRA_ANTES = 'Cobra antes de entregar';
export const AVISO_VOCEAR = '⚠ No se pudo avisar por WhatsApp — vocear al cliente';

type Props = {
  pedido: Pedido;
  zonaHoraria: string;
  ocupado: boolean;
  error?: string;
  /** Reimpresión aceptada para este pedido (030/RF-12). */
  aviso?: string;
  /** Abre la confirmación de cobro (RF-16). */
  onCobrar: () => void;
  onEntregar: () => void;
  /** Abre el diálogo de cancelación (018/RF-01, RF-02). */
  onCancelar: () => void;
  /** Reimprime el ticket de la estación elegida en «¿Qué ticket reimprimir?» (030/RF-11). */
  onReimprimir: (estacion: EstacionReimpresion) => void;
};

/** Un pedido en la vista Caja (017/RF-12, RF-16, RF-17; 018/RF-01; 020/RF-07; 030/RF-11, RF-12, RF-14). */
export function PedidoCaja({
  pedido,
  zonaHoraria,
  ocupado,
  error,
  aviso,
  onCobrar,
  onEntregar,
  onCancelar,
  onReimprimir,
}: Props) {
  const [preguntando, setPreguntando] = useState(false);
  const cerrarPregunta = useCallback(() => setPreguntando(false), []);
  // `ocupado` llega después de cerrar el diálogo: si el foco ya volvió a «Reimprimir», al deshabilitarse pasa a la
  // tarjeta (030/RF-14).
  const botonReimprimir = useRef<HTMLButtonElement>(null);
  useLayoutEffect(() => {
    const boton = botonReimprimir.current;
    if (ocupado && boton && document.activeElement === boton) enfocarTarjeta(boton);
  }, [ocupado]);
  const lista = pedido.estado === 'ListaParaEntrega';
  const cancelable = pedido.estado === 'Confirmada' || pedido.estado === 'EnPreparacion';
  const idAviso = `cobra-antes-${pedido.id}`;
  return (
    <article aria-label={`Pedido #${pedido.numero}`} className={estilos.pedido}>
      <header className={estilos.cabecera}>
        <span className={estilos.numero}>#{pedido.numero}</span>
        <span className={estilos.estado}>{NOMBRES_ESTADO[pedido.estado]}</span>
        <span className={pedido.pagado ? estilos.pagado : estilos.porCobrar}>{pedido.pagado ? 'Pagado' : 'Por cobrar'}</span>
      </header>
      <p className={estilos.datos}>
        <span>{horaEnZona(pedido.creadoEn, zonaHoraria)}</span>
        <span>{NOMBRES_CANAL[pedido.canal]}</span>
      </p>
      <p className={estilos.cliente}>
        <span>{pedido.nombreCliente}</span>
        <span>{pedido.telefonoCliente}</span>
      </p>
      <p className={estilos.total}>{formatearPrecio(pedido.total)}</p>
      {lista && pedido.avisoListaFallido && (
        <p role="status" className={estilos.avisoVocear}>
          {AVISO_VOCEAR}
        </p>
      )}
      {aviso && (
        <p role="status" className={estilos.avisoReimpresion}>
          {aviso}
        </p>
      )}
      {error && (
        <p role="alert" className={estilos.error}>
          {error}
        </p>
      )}
      <div className={estilos.acciones}>
        {!pedido.pagado && (
          <button type="button" className={estilos.accion} disabled={ocupado} onClick={onCobrar}>
            Pagado
          </button>
        )}
        {lista && (
          <button
            type="button"
            className={estilos.accion}
            disabled={ocupado || !pedido.pagado}
            aria-describedby={pedido.pagado ? undefined : idAviso}
            onClick={onEntregar}
          >
            Entregada
          </button>
        )}
        {cancelable && (
          <button type="button" className={estilos.cancelar} disabled={ocupado} onClick={onCancelar}>
            Cancelar
          </button>
        )}
        <button
          ref={botonReimprimir}
          type="button"
          className={estilos.reimprimir}
          disabled={ocupado}
          onClick={() => setPreguntando(true)}
        >
          Reimprimir
        </button>
      </div>
      {lista && !pedido.pagado && (
        <p id={idAviso} className={estilos.aviso}>
          {AVISO_COBRA_ANTES}
        </p>
      )}
      {preguntando && (
        <DialogoReimpresion
          onCerrar={cerrarPregunta}
          onElegir={(estacion) => {
            setPreguntando(false);
            onReimprimir(estacion);
          }}
        />
      )}
    </article>
  );
}
