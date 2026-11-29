import { urlApi } from '../api/cliente';
import type { Identidad } from '../restaurante/api';
import estilos from './EncabezadoPublico.module.css';

/** Encabezado de marca de las páginas públicas (sin usuario ni cierre de sesión). */
export function EncabezadoPublico({ identidad }: { identidad: Identidad }) {
  return (
    <header className={estilos.marca}>
      {identidad.logoUrl && (
        <img className={estilos.logo} src={urlApi(identidad.logoUrl)} alt={`Logo de ${identidad.nombre}`} />
      )}
      <p className={estilos.nombre}>{identidad.nombre}</p>
    </header>
  );
}
