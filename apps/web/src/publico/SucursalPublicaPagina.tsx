import { useQuery } from '@tanstack/react-query';
import { Link, Navigate, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio } from './api';
import { claveMenu, obtenerMenu } from './apiMenu';
import { EncabezadoPublico } from './EncabezadoPublico';
import { MenuSucursal } from './MenuSucursal';
import estilos from './SucursalPublicaPagina.module.css';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

export const ERROR_MENU = 'No se pudo cargar el menú. Inténtalo de nuevo.';

/** Página pública de una sucursal activa (008) con su menú en línea (012/RF-06 a RF-10). */
export function SucursalPublicaPagina() {
  const identidad = useOutletContext<Identidad>();
  const { sucursal: slugSucursal = '' } = useParams();
  const slug = identidad.slug;
  // Misma clave que la portada: al volver no se repite la petición.
  const consulta = useQuery({
    queryKey: claveDirectorio(slug),
    queryFn: () => obtenerDirectorio(slug),
    refetchInterval: 60_000,
  });

  const sucursal = consulta.data?.find((s) => s.slug === slugSucursal);
  const menu = useQuery({
    queryKey: claveMenu(slug, slugSucursal),
    queryFn: () => obtenerMenu(slug, slugSucursal),
    enabled: sucursal !== undefined,
    // Un solo reintento ante un fallo del servidor: el cliente ve pronto el aviso (y un 404 no se reintenta).
    retry: (fallos, error) => !(error instanceof ErrorApi && error.estado < 500) && fallos < 1,
  });

  const menuNoDisponible = menu.error instanceof ErrorApi && menu.error.estado === 404;
  if ((consulta.data && !sucursal) || menuNoDisponible) {
    return <Navigate replace to={`/r/${slug}`} state={{ sucursalNoDisponible: true }} />;
  }

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      <main className={estilos.contenido}>
        {consulta.isPending && <p>Cargando…</p>}
        {consulta.isError && !sucursal && (
          <p role="alert" className={estilos.aviso}>
            No se pudo cargar la sucursal. Inténtalo de nuevo.
          </p>
        )}
        {sucursal && (
          <>
            <h1 className={estilos.titulo}>{sucursal.nombre}</h1>
            {!sucursal.abierta && (
              <p role="status" className={estilos.aviso}>
                {sucursal.estado}
              </p>
            )}
            {menu.isPending && <p>Cargando el menú…</p>}
            {menu.isError && (
              <p role="alert" className={estilos.aviso}>
                {ERROR_MENU}
              </p>
            )}
            {menu.data && <MenuSucursal menu={menu.data} />}
            <p className={estilos.whatsApp}>
              <a href={enlaceWhatsApp(sucursal.whatsApp)} target="_blank" rel="noopener noreferrer">
                {formatearWhatsApp(sucursal.whatsApp)}
              </a>
            </p>
          </>
        )}
        <Link to={`/r/${slug}`}>Ver todas las sucursales</Link>
      </main>
    </div>
  );
}
