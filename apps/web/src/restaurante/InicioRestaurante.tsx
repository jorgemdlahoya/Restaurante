import { useQuery } from '@tanstack/react-query';
import { useOutletContext } from 'react-router';
import { claveMiSesion, obtenerMiSesion } from '../sesion/miSesion';
import { MENSAJE_SIN_SUCURSALES } from './LoginRestaurante';
import type { Rol } from '../api/auth';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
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

// 032/RF-08: las secciones viven en el menú lateral (`MenuLateral`); Inicio sólo remite a él.
function ContenidoInicio({ identidad }: { identidad: Identidad }) {
  const { sesion } = useSesion();
  const esGeneral = sesion?.rol === 'administrador_general';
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
      <p className={estilos.pista}>Abre el menú para ver las secciones.</p>
    </MarcoRestaurante>
  );
}
