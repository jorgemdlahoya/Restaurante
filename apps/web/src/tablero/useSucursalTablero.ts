import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { claveMiSesion, obtenerMiSesion, type SucursalDeSesion } from '../sesion/miSesion';
import { useSesion } from '../sesion/ProveedorSesion';
import { listarSucursales } from '../sucursales/api';

const clave = (slug: string) => `tablero.sucursal.${slug}`;

function leer(slug: string): string | null {
  try {
    return sessionStorage.getItem(clave(slug));
  } catch {
    return null;
  }
}

function guardar(slug: string, sucursal: string) {
  try {
    sessionStorage.setItem(clave(slug), sucursal);
  } catch {
    // Almacenamiento bloqueado: la elección vale mientras la página siga abierta.
  }
}

/**
 * Sucursales accesibles para el tablero (RF-05), como en Agotados: el general ve todas las activas y el resto,
 * las suyas. Recuerda la última elegida en `sessionStorage` (`tablero.sucursal.{slug}`).
 */
export function useSucursalTablero(slugRestaurante: string) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const esGeneral = sesion?.rol === 'administrador_general';
  const [elegida, setElegida] = useState<string | null>(() => leer(slugRestaurante));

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

  const elegir = (slug: string) => {
    setElegida(slug);
    guardar(slugRestaurante, slug);
  };

  return { sucursales, sucursal, elegir, error: todas.error ?? miSesion.error };
}
