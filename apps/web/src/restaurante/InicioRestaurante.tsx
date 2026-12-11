import { useQuery } from '@tanstack/react-query';
import { Link, useOutletContext } from 'react-router';
import { claveMiSesion, obtenerMiSesion } from '../sesion/miSesion';
import { MENSAJE_SIN_SUCURSALES } from './LoginRestaurante';
import type { Rol } from '../api/auth';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { ROLES_IMPRESORAS } from '../impresoras/ImpresorasPagina';
import { ROLES_CAJA } from '../tablero/TableroCajaPagina';
import { ROLES_COCINA } from '../tablero/TableroCocinaPagina';
import type { Identidad } from './api';
import estilos from './InicioRestaurante.module.css';
import { MarcoRestaurante } from './MarcoRestaurante';

export const ROLES_RESTAURANTE: Rol[] = ['administrador_general', 'administrador_sucursal', 'cajero', 'cocinero'];

export function InicioRestaurante() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={ROLES_RESTAURANTE} slug={identidad.slug}>
      <ContenidoInicio identidad={identidad} />
    </RutaProtegida>
  );
}

function ContenidoInicio({ identidad }: { identidad: Identidad }) {
  const { sesion } = useSesion();
  const esGeneral = sesion?.rol === 'administrador_general';
  const gestionaUsuarios = esGeneral || sesion?.rol === 'administrador_sucursal';
  const miSesion = useQuery({
    queryKey: claveMiSesion(identidad.slug),
    queryFn: () => obtenerMiSesion(sesion?.token ?? '', identidad.slug),
    enabled: !esGeneral,
  });
  const sinSucursales = !esGeneral && miSesion.data?.sucursales.length === 0;
  return (
    <MarcoRestaurante identidad={identidad}>
      <h1 className={estilos.titulo}>Inicio</h1>
      {sinSucursales && (
        <p role="status" className={estilos.aviso}>
          {MENSAJE_SIN_SUCURSALES}
        </p>
      )}
      {sesion && (
        <nav aria-label="Secciones" className={estilos.secciones}>
          {esGeneral && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/sucursales`}>
              Sucursales
            </Link>
          )}
          {esGeneral && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/menu/categorias`}>
              Menú
            </Link>
          )}
          {esGeneral && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/menu/modificadores`}>
              Modificadores
            </Link>
          )}
          {/* 010/RF-09: los cuatro roles de restaurante consultan los agotados de sus sucursales. */}
          <Link className={estilos.enlace} to={`/r/${identidad.slug}/disponibilidad`}>
            Agotados
          </Link>
          {/* 017/RF-23: el tablero de Cocina, para los roles que preparan pedidos. */}
          {ROLES_COCINA.includes(sesion.rol) && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/tablero/cocina`}>
              Cocina
            </Link>
          )}
          {/* 017/RF-23: el tablero de Caja, para los roles que cobran y entregan. */}
          {ROLES_CAJA.includes(sesion.rol) && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/tablero/caja`}>
              Caja
            </Link>
          )}
          {/* 021/RF-09: las impresoras de la sucursal, sólo para los administradores. */}
          {ROLES_IMPRESORAS.includes(sesion.rol) && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/impresoras`}>
              Impresoras
            </Link>
          )}
          {gestionaUsuarios && (
            <Link className={estilos.enlace} to={`/r/${identidad.slug}/usuarios`}>
              Usuarios
            </Link>
          )}
        </nav>
      )}
    </MarcoRestaurante>
  );
}
