import { useId } from 'react';
import { Link } from 'react-router';
import type { SucursalDirectorio } from './api';
import estilos from './TarjetaSucursal.module.css';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

type Props = { slugRestaurante: string; sucursal: SucursalDirectorio };

export function TarjetaSucursal({ slugRestaurante, sucursal }: Props) {
  const idTitulo = useId();
  return (
    <article className={estilos.tarjeta} aria-labelledby={idTitulo}>
      <h2 id={idTitulo} className={estilos.nombre}>
        {sucursal.nombre}
      </h2>
      <p className={estilos.direccion}>{sucursal.direccion}</p>
      <a
        className={estilos.whatsApp}
        href={enlaceWhatsApp(sucursal.whatsApp)}
        target="_blank"
        rel="noopener noreferrer"
      >
        {formatearWhatsApp(sucursal.whatsApp)}
      </a>
      <p className={sucursal.abierta ? estilos.estadoAbierto : estilos.estadoCerrado}>{sucursal.estado}</p>
      {sucursal.abierta ? (
        <Link
          className={estilos.pedir}
          to={`/r/${encodeURIComponent(slugRestaurante)}/s/${encodeURIComponent(sucursal.slug)}`}
        >
          Pedir en línea
        </Link>
      ) : (
        <button type="button" className={estilos.pedir} disabled>
          Pedir en línea
        </button>
      )}
    </article>
  );
}
