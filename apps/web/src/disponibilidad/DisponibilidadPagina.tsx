import { useQuery } from '@tanstack/react-query';
import { useId, useState } from 'react';
import { useOutletContext } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { mensajeDeError } from '../menu/mensajeError';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { ROLES_RESTAURANTE } from '../restaurante/InicioRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { claveMiSesion, obtenerMiSesion, type SucursalDeSesion } from '../sesion/miSesion';
import { useSesion } from '../sesion/ProveedorSesion';
import { listarSucursales } from '../sucursales/api';
import { claveDisponibilidad, obtenerDisponibilidad } from './api';
import estilos from './DisponibilidadPagina.module.css';
import { ListaDisponibilidad } from './ListaDisponibilidad';

export const AVISO_SOLO_LECTURA = 'Sólo el administrador o la cocina pueden cambiar la disponibilidad.';
export const SUCURSAL_NO_DISPONIBLE = 'Sucursal no disponible';

/** `/r/{slug}/disponibilidad`: lo agotado en cada sucursal (010/RF-09). */
export function DisponibilidadPagina() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={ROLES_RESTAURANTE} slug={identidad.slug}>
      {/* El selector de la página sustituye al del encabezado, que en el general lleva al detalle de la sucursal. */}
      <MarcoRestaurante identidad={identidad} sinSelectorSucursal>
        <Agotados slugRestaurante={identidad.slug} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function Agotados({ slugRestaurante }: { slugRestaurante: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const esGeneral = sesion?.rol === 'administrador_general';
  const puedeCambiar = sesion?.rol !== 'cajero';
  const idSelector = useId();
  const [elegida, setElegida] = useState<string | null>(null);

  // El general ve todas las sucursales activas; el resto, las suyas (004/RF-16).
  const todas = useQuery({
    queryKey: ['sucursales', slugRestaurante],
    queryFn: () => listarSucursales(token, slugRestaurante),
    enabled: esGeneral,
  });
  const miSesion = useQuery({
    queryKey: claveMiSesion(slugRestaurante),
    queryFn: () => obtenerMiSesion(token, slugRestaurante),
    enabled: !esGeneral,
  });
  const sucursales: SucursalDeSesion[] | undefined = esGeneral
    ? todas.data?.filter((s) => s.activa).map((s) => ({ slug: s.slug, nombre: s.nombre }))
    : miSesion.data?.sucursales;

  const sucursal =
    sucursales?.find((s) => s.slug === elegida) ??
    sucursales?.find((s) => s.slug === sesion?.sucursalActiva) ??
    sucursales?.[0];

  const disponibilidad = useQuery({
    queryKey: claveDisponibilidad(slugRestaurante, sucursal?.slug ?? ''),
    queryFn: () => obtenerDisponibilidad(token, slugRestaurante, sucursal!.slug),
    enabled: sucursal !== undefined,
  });

  const errorSucursales = todas.error ?? miSesion.error;

  return (
    <>
      <h1 className={estilos.titulo}>Agotados</h1>
      {sucursales && sucursales.length > 1 && (
        <div className={estilos.selector}>
          <label htmlFor={idSelector}>Sucursal</label>
          <select id={idSelector} value={sucursal?.slug} onChange={(e) => setElegida(e.target.value)}>
            {sucursales.map((s) => (
              <option key={s.slug} value={s.slug}>
                {s.nombre}
              </option>
            ))}
          </select>
        </div>
      )}
      {sucursales && sucursales.length === 1 && <p className={estilos.selector}>Sucursal: {sucursales[0].nombre}</p>}
      {!puedeCambiar && (
        <p role="status" className={estilos.aviso}>
          {AVISO_SOLO_LECTURA}
        </p>
      )}

      {errorSucursales && <p role="alert">{mensajeDeError(errorSucursales, 'No se pudieron cargar las sucursales.')}</p>}
      {sucursales && sucursales.length === 0 && <p>No tienes sucursales activas.</p>}
      {disponibilidad.isPending && sucursal && <p>Cargando…</p>}
      {disponibilidad.isError && (
        <p role="alert">
          {disponibilidad.error instanceof ErrorApi && disponibilidad.error.estado === 404
            ? SUCURSAL_NO_DISPONIBLE
            : mensajeDeError(disponibilidad.error, 'No se pudo cargar la disponibilidad.')}
        </p>
      )}
      {disponibilidad.data && <ListaDisponibilidad disponibilidad={disponibilidad.data} puedeCambiar={puedeCambiar} />}
    </>
  );
}
