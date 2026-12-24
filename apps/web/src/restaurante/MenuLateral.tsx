import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { createPortal } from 'react-dom';
import { Link, useLocation } from 'react-router';
import type { Rol } from '../api/auth';
import estilos from './MenuLateral.module.css';
import { rutaRelativa, SECCION_INICIO, seccionActual, seccionesVisibles, type SeccionRestaurante } from './seccionesRestaurante';

type Props = { slug: string; nombreRestaurante: string; rol: Rol };

export function MenuLateral({ slug, nombreRestaurante, rol }: Props) {
  const [abierto, setAbierto] = useState(false);
  const dialogoRef = useRef<HTMLDialogElement>(null);
  const abrirRef = useRef<HTMLButtonElement>(null);
  const cerrarRef = useRef<HTMLButtonElement>(null);
  const { pathname } = useLocation();
  const actual = seccionActual(rutaRelativa(pathname));

  function abrir() {
    dialogoRef.current?.showModal();
    cerrarRef.current?.focus();
    setAbierto(true);
  }

  function cerrar() {
    if (dialogoRef.current?.open) dialogoRef.current.close();
  }

  // También cubre «Atrás»: el panel no debe quedar abierto sobre otra pantalla.
  useEffect(cerrar, [pathname]);

  function alCerrarse() {
    setAbierto(false);
    abrirRef.current?.focus();
  }

  // RF-07: `showModal()` deja salir el foco hacia el navegador al final del panel; Tab da la vuelta dentro.
  function atraparFoco(e: KeyboardEvent<HTMLDialogElement>) {
    if (e.key !== 'Tab') return;
    const enfocables = Array.from(e.currentTarget.querySelectorAll<HTMLElement>('a[href], button'));
    const primero = enfocables[0];
    const ultimo = enfocables[enfocables.length - 1];
    if (!primero || !ultimo) return;
    if (e.shiftKey && document.activeElement === primero) {
      e.preventDefault();
      ultimo.focus();
    } else if (!e.shiftKey && document.activeElement === ultimo) {
      e.preventDefault();
      primero.focus();
    }
  }

  function enlace({ nombre, ruta }: SeccionRestaurante) {
    return (
      <Link
        key={ruta}
        to={`/r/${slug}/${ruta}`}
        className={estilos.enlace}
        aria-current={nombre === actual ? 'page' : undefined}
        onClick={cerrar}
      >
        {nombre}
      </Link>
    );
  }

  return (
    <>
      <button
        ref={abrirRef}
        type="button"
        className={estilos.abrir}
        aria-label="Abrir menú"
        aria-haspopup="dialog"
        aria-expanded={abierto}
        onClick={abrir}
      >
        <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
          <path d="M3 6h18M3 12h18M3 18h18" />
        </svg>
      </button>
      {/* Fuera del encabezado: el panel ocupa toda la altura y su nombre no se confunde con el de la marca. */}
      {createPortal(
      <dialog
        ref={dialogoRef}
        className={estilos.panel}
        aria-label="Menú"
        onClose={alCerrarse}
        onKeyDown={atraparFoco}
        onCancel={(e) => {
          e.preventDefault();
          cerrar();
        }}
        onClick={(e) => {
          // El contenido cubre todo el panel: sólo un clic en el fondo tiene al diálogo como destino.
          if (e.target === e.currentTarget) cerrar();
        }}
      >
        <div className={estilos.contenido}>
          <div className={estilos.cabecera}>
            <span className={estilos.nombre}>{nombreRestaurante}</span>
            <button ref={cerrarRef} type="button" className={estilos.cerrar} aria-label="Cerrar menú" onClick={cerrar}>
              ×
            </button>
          </div>
          <nav className={estilos.secciones} aria-label="Secciones">
            {enlace(SECCION_INICIO)}
            <hr className={estilos.divisoria} />
            {seccionesVisibles(rol).map(enlace)}
          </nav>
        </div>
      </dialog>,
        document.body,
      )}
    </>
  );
}
