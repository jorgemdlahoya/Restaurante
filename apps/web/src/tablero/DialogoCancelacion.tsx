import { useEffect, useId, useRef, useState, type KeyboardEvent as EventoTeclado } from 'react';
import { formatearPrecio } from '../menu/precio';
import type { MotivoCancelacion } from './apiTablero';
import estilos from './DialogoCancelacion.module.css';
import { MOTIVOS_CANCELACION } from './presentacion';

/** Máximo del texto libre de "Otro" (igual que el servidor). */
export const MAX_DETALLE = 200;

const ENFOCABLES = 'input:not([disabled]), textarea:not([disabled]), button:not([disabled])';

/** Elementos a los que llega Tab: de un grupo de radios, sólo el marcado (o el primero si ninguno lo está). */
export function tabulables(raiz: HTMLElement): HTMLElement[] {
  const todos = Array.from(raiz.querySelectorAll<HTMLElement>(ENFOCABLES));
  return todos.filter((el) => {
    if (!(el instanceof HTMLInputElement) || el.type !== 'radio') return true;
    const grupo = todos.filter((o): o is HTMLInputElement => o instanceof HTMLInputElement && o.type === 'radio' && o.name === el.name);
    const marcado = grupo.find((o) => o.checked);
    return marcado ? marcado === el : grupo[0] === el;
  });
}

/** Si el abridor ya no sirve, el foco va al encabezado de la página en lugar de caer en body. */
function enfocarRespaldo() {
  const titulo = document.querySelector<HTMLElement>('h1');
  if (!titulo) return;
  if (!titulo.hasAttribute('tabindex')) titulo.tabIndex = -1;
  titulo.focus();
}

type Props = {
  numero: number;
  total: number;
  pagado: boolean;
  enviando: boolean;
  onConfirmar: (motivo: MotivoCancelacion, detalle: string | null) => void;
  onVolver: () => void;
};

/**
 * Cancelación de un pedido desde Caja (018/RF-02, RF-03): motivo de lista fija, texto libre con "Otro" y aviso de
 * devolución si ya se cobró. Escape equivale a "Volver".
 */
export function DialogoCancelacion({ numero, total, pagado, enviando, onConfirmar, onVolver }: Props) {
  const idTitulo = useId();
  const idDetalle = useId();
  const primero = useRef<HTMLInputElement>(null);
  const [motivo, setMotivo] = useState<MotivoCancelacion | null>(null);
  const [detalle, setDetalle] = useState('');

  const contenedor = useRef<HTMLDivElement>(null);

  // Foco (018/RNF-04): al abrir va al primer motivo y al cerrar vuelve al elemento que abrió el diálogo (el botón
  // "Cancelar" de la tarjeta), si todavía existe.
  useEffect(() => {
    const abridor = document.activeElement;
    primero.current?.focus();
    return () => {
      if (!(abridor instanceof HTMLElement) || !abridor.isConnected) return enfocarRespaldo();
      abridor.focus();
      // Deshabilitado (p. ej. tarjeta ocupada) u oculto: el foco no se movió y caería en body.
      if (document.activeElement !== abridor) enfocarRespaldo();
    };
  }, []);

  // Mientras envía se deshabilitan los controles; el foco se queda en el diálogo y no cae en body.
  useEffect(() => {
    if (enviando) contenedor.current?.focus();
  }, [enviando]);

  const atraparTab = (e: EventoTeclado<HTMLDivElement>) => {
    if (e.key !== 'Tab') return;
    const dialogo = contenedor.current;
    if (!dialogo) return;
    const enfocables = tabulables(dialogo);
    if (enfocables.length === 0) {
      e.preventDefault();
      dialogo.focus();
      return;
    }
    const primerEnfocable = enfocables[0];
    const ultimo = enfocables[enfocables.length - 1];
    const activo = document.activeElement;
    if (e.shiftKey && (activo === primerEnfocable || activo === dialogo)) {
      e.preventDefault();
      ultimo.focus();
    } else if (!e.shiftKey && (activo === ultimo || activo === dialogo)) {
      e.preventDefault();
      primerEnfocable.focus();
    }
  };

  useEffect(() => {
    const alTeclear = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && !enviando) onVolver();
    };
    document.addEventListener('keydown', alTeclear);
    return () => document.removeEventListener('keydown', alTeclear);
  }, [onVolver, enviando]);

  const detalleLimpio = detalle.trim();
  const valido = motivo !== null && (motivo !== 'Otro' || (detalleLimpio.length > 0 && detalleLimpio.length <= MAX_DETALLE));

  return (
    <div className={estilos.fondo}>
      <div
        ref={contenedor}
        role="dialog"
        aria-modal="true"
        aria-labelledby={idTitulo}
        tabIndex={-1}
        className={estilos.dialogo}
        onKeyDown={atraparTab}
      >
        <h2 id={idTitulo} className={estilos.titulo}>
          Cancelar el pedido #{numero}
        </h2>
        {pagado && <p className={estilos.advertencia}>⚠ Este pedido ya se cobró: devuelve {formatearPrecio(total)} al cliente.</p>}
        <fieldset className={estilos.motivos} disabled={enviando}>
          <legend className={estilos.leyenda}>Motivo</legend>
          {MOTIVOS_CANCELACION.map(({ valor, texto }, i) => (
            <label key={valor} className={estilos.opcion}>
              <input
                ref={i === 0 ? primero : undefined}
                type="radio"
                name={`motivo-${numero}`}
                value={valor}
                checked={motivo === valor}
                onChange={() => setMotivo(valor)}
              />
              {texto}
            </label>
          ))}
        </fieldset>
        {motivo === 'Otro' && (
          <div className={estilos.campo}>
            <label htmlFor={idDetalle}>Escribe el motivo</label>
            <textarea
              id={idDetalle}
              className={estilos.texto}
              maxLength={MAX_DETALLE}
              rows={3}
              value={detalle}
              disabled={enviando}
              onChange={(e) => setDetalle(e.target.value)}
            />
          </div>
        )}
        <div className={estilos.botones}>
          <button type="button" className={estilos.secundario} disabled={enviando} onClick={onVolver}>
            Volver
          </button>
          <button
            type="button"
            className={estilos.peligro}
            disabled={!valido || enviando}
            onClick={() => motivo && onConfirmar(motivo, motivo === 'Otro' ? detalleLimpio : null)}
          >
            {enviando ? 'Cancelando…' : 'Sí, cancelar pedido'}
          </button>
        </div>
      </div>
    </div>
  );
}
