import type { ReactNode } from 'react';
import { Link } from 'react-router';
import estilos from './PiePublico.module.css';

/** Pie de las páginas públicas con el enlace al aviso de privacidad (014/RF-10) y los enlaces propios de cada página. */
export function PiePublico({ slug, children }: { slug: string; children?: ReactNode }) {
  return (
    <footer className={estilos.pie}>
      {children}
      <Link to={`/r/${encodeURIComponent(slug)}/aviso-de-privacidad`}>Aviso de privacidad</Link>
    </footer>
  );
}
