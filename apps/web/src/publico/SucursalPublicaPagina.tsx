import { useQuery } from '@tanstack/react-query';
import { Link, Navigate, useOutletContext, useParams } from 'react-router';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio } from './api';
import { EncabezadoPublico } from './EncabezadoPublico';
import estilos from './SucursalPublicaPagina.module.css';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

export const MENSAJE_MENU_PRONTO = 'El menú en línea estará disponible pronto';

/** Página pública de una sucursal activa (feature 008); el menú en línea llegará después. */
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
  if (consulta.data && !sucursal) {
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
            <p className={estilos.aviso}>{MENSAJE_MENU_PRONTO}</p>
            <p>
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
