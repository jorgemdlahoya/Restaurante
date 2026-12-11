import { useEffect, useId, useRef, useState } from 'react';
import estilos from './ImpresorasPagina.module.css';

/** 021/RF-09: el código de vinculación se muestra una sola vez. */
export const AVISO_CODIGO = 'Cópialo ahora en la app de impresión: no se volverá a mostrar.';

/** Pone el foco en el primer botón al abrirse y lo devuelve a quien lo abrió al cerrarse. */
function useFocoDialogo() {
  const primero = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    const abridor = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    primero.current?.focus();
    return () => {
      if (abridor?.isConnected) abridor.focus();
    };
  }, []);
  return primero;
}

/** Diálogo con el código de vinculación recién generado (alta o regeneración). */
export function DialogoCodigo({ nombre, codigo, onCerrar }: { nombre: string; codigo: string; onCerrar: () => void }) {
  const idTitulo = useId();
  const primero = useFocoDialogo();
  const [copiado, setCopiado] = useState(false);

  async function copiar() {
    try {
      await navigator.clipboard.writeText(codigo);
      setCopiado(true);
    } catch {
      setCopiado(false);
    }
  }

  return (
    <div className={estilos.fondo}>
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby={idTitulo}
        className={estilos.dialogo}
        onKeyDown={(e) => e.key === 'Escape' && onCerrar()}
      >
        <h2 id={idTitulo} className={estilos.tituloDialogo}>
          Código de vinculación
        </h2>
        <p>{nombre}</p>
        <p className={estilos.codigo}>
          <code>{codigo}</code>
        </p>
        <p className={estilos.advertencia}>{AVISO_CODIGO}</p>
        {copiado && <p role="status">Código copiado.</p>}
        <div className={estilos.botones}>
          <button ref={primero} type="button" className={estilos.secundario} onClick={copiar}>
            Copiar
          </button>
          <button type="button" className={estilos.primario} onClick={onCerrar}>
            Listo
          </button>
        </div>
      </div>
    </div>
  );
}

/** Confirmación de una acción que deja al teléfono sin imprimir (regenerar el código o dar de baja). */
export function DialogoConfirmacion({
  texto,
  accion,
  ocupado,
  onConfirmar,
  onCancelar,
}: {
  texto: string;
  accion: string;
  ocupado: boolean;
  onConfirmar: () => void;
  onCancelar: () => void;
}) {
  const idTexto = useId();
  const primero = useFocoDialogo();
  return (
    <div className={estilos.fondo}>
      <div
        role="alertdialog"
        aria-modal="true"
        aria-labelledby={idTexto}
        className={estilos.dialogo}
        onKeyDown={(e) => e.key === 'Escape' && onCancelar()}
      >
        <p id={idTexto} className={estilos.tituloDialogo}>
          {texto}
        </p>
        <div className={estilos.botones}>
          <button ref={primero} type="button" className={estilos.secundario} disabled={ocupado} onClick={onCancelar}>
            Cancelar
          </button>
          <button type="button" className={estilos.peligro} disabled={ocupado} onClick={onConfirmar}>
            {accion}
          </button>
        </div>
      </div>
    </div>
  );
}
