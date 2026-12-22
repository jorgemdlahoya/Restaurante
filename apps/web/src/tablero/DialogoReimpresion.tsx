import { useEffect, useId, useRef, type KeyboardEvent as EventoTeclado } from 'react';
import type { EstacionReimpresion } from './apiTablero';
import estilos from './DialogoReimpresion.module.css';

const ESTACIONES: EstacionReimpresion[] = ['Mostrador', 'Cocina'];

type Props = {
  onElegir: (estacion: EstacionReimpresion) => void;
  onCerrar: () => void;
};

/**
 * Pregunta qué ticket reimprimir desde Caja (030/RF-11). Escape y «Cancelar» cierran sin enviar nada. Al abrir, el
 * foco va a la primera estación; al cerrar vuelve al botón que abrió el diálogo, si todavía existe.
 */
export function DialogoReimpresion({ onElegir, onCerrar }: Props) {
  const idTitulo = useId();
  const contenedor = useRef<HTMLDivElement>(null);
  const primero = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const abridor = document.activeElement;
    primero.current?.focus();
    return () => {
      if (abridor instanceof HTMLElement && abridor.isConnected) abridor.focus();
    };
  }, []);

  useEffect(() => {
    const alTeclear = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onCerrar();
    };
    document.addEventListener('keydown', alTeclear);
    return () => document.removeEventListener('keydown', alTeclear);
  }, [onCerrar]);

  const atraparTab = (e: EventoTeclado<HTMLDivElement>) => {
    if (e.key !== 'Tab' || !contenedor.current) return;
    const botones = Array.from(contenedor.current.querySelectorAll<HTMLButtonElement>('button:not([disabled])'));
    if (botones.length === 0) return;
    const [inicio, fin] = [botones[0], botones[botones.length - 1]];
    const activo = document.activeElement;
    if (e.shiftKey && (activo === inicio || activo === contenedor.current)) {
      e.preventDefault();
      fin.focus();
    } else if (!e.shiftKey && (activo === fin || activo === contenedor.current)) {
      e.preventDefault();
      inicio.focus();
    }
  };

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
          ¿Qué ticket reimprimir?
        </h2>
        <div className={estilos.estaciones}>
          {ESTACIONES.map((estacion, i) => (
            <button
              key={estacion}
              ref={i === 0 ? primero : undefined}
              type="button"
              className={estilos.estacion}
              onClick={() => onElegir(estacion)}
            >
              {estacion}
            </button>
          ))}
        </div>
        <div className={estilos.botones}>
          <button type="button" className={estilos.secundario} onClick={onCerrar}>
            Cancelar
          </button>
        </div>
      </div>
    </div>
  );
}
