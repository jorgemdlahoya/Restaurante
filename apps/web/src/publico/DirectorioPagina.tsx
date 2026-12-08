import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Link, useLocation, useNavigate, useOutletContext } from 'react-router';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio } from './api';
import estilos from './DirectorioPagina.module.css';
import { EncabezadoPublico } from './EncabezadoPublico';
import { PiePublico } from './PiePublico';
import { TarjetaSucursal } from './TarjetaSucursal';

export const MENSAJE_SIN_SUCURSALES_DIRECTORIO = 'Por ahora no hay sucursales disponibles.';
export const MENSAJE_ERROR_DIRECTORIO = 'No se pudo cargar el directorio. Inténtalo de nuevo.';
export const MENSAJE_SUCURSAL_NO_DISPONIBLE = 'Esa sucursal no está disponible.';

/** Portada pública del restaurante: directorio de sucursales activas (feature 008). */
export function DirectorioPagina() {
  const identidad = useOutletContext<Identidad>();
  const ubicacion = useLocation();
  const navegar = useNavigate();
  const slug = identidad.slug;
  const consulta = useQuery({
    queryKey: claveDirectorio(slug),
    queryFn: () => obtenerDirectorio(slug),
    // El estado abierto/cerrado cambia con la hora: se refresca cada minuto.
    refetchInterval: 60_000,
  });
  // El aviso se lee una sola vez y luego se limpia el estado del historial para que no reaparezca al recargar.
  const [sucursalNoDisponible] = useState(
    () => (ubicacion.state as { sucursalNoDisponible?: boolean } | null)?.sucursalNoDisponible === true,
  );
  useEffect(() => {
    if (sucursalNoDisponible) {
      navegar(ubicacion.pathname, { replace: true, state: null });
    }
    // Sólo al montar: el valor inicial ya está guardado.
  }, []);

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      <main className={estilos.contenido}>
        <h1 className={estilos.titulo}>Nuestras sucursales</h1>
        {sucursalNoDisponible && (
          <p role="status" className={estilos.aviso}>
            {MENSAJE_SUCURSAL_NO_DISPONIBLE}
          </p>
        )}
        {consulta.isError && (
          <p role="alert" className={estilos.aviso}>
            {MENSAJE_ERROR_DIRECTORIO}
          </p>
        )}
        {consulta.isPending && <p>Cargando…</p>}
        {consulta.data && consulta.data.length === 0 && <p>{MENSAJE_SIN_SUCURSALES_DIRECTORIO}</p>}
        {consulta.data && consulta.data.length > 0 && (
          <ul className={estilos.lista}>
            {consulta.data.map((sucursal) => (
              <li key={sucursal.slug}>
                <TarjetaSucursal slugRestaurante={slug} sucursal={sucursal} />
              </li>
            ))}
          </ul>
        )}
      </main>
      <PiePublico slug={slug}>
        <Link to={`/r/${slug}/login`}>Acceso del personal</Link>
      </PiePublico>
    </div>
  );
}
