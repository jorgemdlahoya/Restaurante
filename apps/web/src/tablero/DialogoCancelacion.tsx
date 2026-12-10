import { useEffect, useId, useRef, useState } from 'react';
import { formatearPrecio } from '../menu/precio';
import type { MotivoCancelacion } from './apiTablero';
import estilos from './DialogoCancelacion.module.css';
import { MOTIVOS_CANCELACION } from './presentacion';

/** Máximo del texto libre de "Otro" (igual que el servidor). */
export const MAX_DETALLE = 200;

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

  useEffect(() => {
    primero.current?.focus();
  }, []);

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
      <div role="dialog" aria-modal="true" aria-labelledby={idTitulo} className={estilos.dialogo}>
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
