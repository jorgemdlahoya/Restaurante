import type { ReactNode } from 'react';
import { useNavigate } from 'react-router';
import { useSesion } from '../sesion/ProveedorSesion';
import { SelectorSucursal } from '../sucursales/SelectorSucursal';
import type { Identidad } from './api';
import { EncabezadoMarca } from './EncabezadoMarca';
import { MenuLateral } from './MenuLateral';
import estilos from './MarcoRestaurante.module.css';

type Props = {
  identidad: Identidad;
  children: ReactNode;
  /** Oculta el selector de sucursal del encabezado en pantallas que traen el suyo (010: Agotados). */
  sinSelectorSucursal?: boolean;
};

/** Pantallas autenticadas del restaurante: encabezado de marca con el menú lateral, "Cerrar sesión" y el contenido. */
export function MarcoRestaurante({ identidad, children, sinSelectorSucursal = false }: Props) {
  const { sesion, cerrar } = useSesion();
  const navegar = useNavigate();

  function cerrarSesion() {
    cerrar();
    navegar(`/r/${identidad.slug}/login`, { replace: true });
  }

  return (
    <>
      <EncabezadoMarca
        identidad={identidad}
        nombreUsuario={sesion?.nombreUsuario ?? ''}
        onCerrarSesion={cerrarSesion}
        menu={sesion ? <MenuLateral slug={identidad.slug} nombreRestaurante={identidad.nombre} rol={sesion.rol} /> : null}
        extra={sesion && !sinSelectorSucursal ? <SelectorSucursal slugRestaurante={identidad.slug} /> : null}
      />
      <main className={estilos.contenido}>{children}</main>
    </>
  );
}
