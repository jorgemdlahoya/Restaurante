import { useEffect, useId, useRef } from 'react';
import { formatearPrecio } from '../menu/precio';
import estilos from './DialogoCobro.module.css';

type Props = {
  numero: number;
  total: number;
  onConfirmar: () => void;
  onCancelar: () => void;
};

/** Confirmación del cobro de un pedido (RF-16). Escape cancela. */
export function DialogoCobro({ numero, total, onConfirmar, onCancelar }: Props) {
  const idTexto = useId();
  const confirmar = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    confirmar.current?.focus();
    const alTeclear = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onCancelar();
    };
    document.addEventListener('keydown', alTeclear);
    return () => document.removeEventListener('keydown', alTeclear);
  }, [onCancelar]);

  return (
    <div className={estilos.fondo}>
      <div role="dialog" aria-modal="true" aria-labelledby={idTexto} className={estilos.dialogo}>
        <p id={idTexto} className={estilos.texto}>
          ¿Confirmas que cobraste el pedido #{numero} por {formatearPrecio(total)}?
        </p>
        <div className={estilos.botones}>
          <button type="button" className={estilos.secundario} onClick={onCancelar}>
            Cancelar
          </button>
          <button ref={confirmar} type="button" className={estilos.principal} onClick={onConfirmar}>
            Sí, cobrado
          </button>
        </div>
      </div>
    </div>
  );
}
