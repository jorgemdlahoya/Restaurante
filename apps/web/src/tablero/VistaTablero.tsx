import type { ReactNode } from 'react';
import { mensajeDeError } from '../menu/mensajeError';
import type { VistaTablero as Vista } from './apiTablero';
import { BarraTablero } from './BarraTablero';
import { SelectorSucursalTablero } from './SelectorSucursalTablero';
import estilos from './TableroPagina.module.css';
import { useAlertaSonora } from './useAlertaSonora';
import { useSucursalTablero } from './useSucursalTablero';
import { useTiempoRealTablero } from './useTiempoRealTablero';

type Props = {
  slugRestaurante: string;
  titulo: string;
  vista: Vista;
  /** Contenido de la sucursal elegida (la lista de pedidos). */
  children: (sucursal: string) => ReactNode;
};

/**
 * Parte común de Cocina y Caja: elige la sucursal (RF-05), abre la conexión en tiempo real (RF-21) y gestiona la
 * alerta sonora (RF-22). Cambiar de sucursal monta de nuevo la vista: cierra la conexión anterior y abre la nueva.
 */
export function VistaTablero({ slugRestaurante, titulo, vista, children }: Props) {
  const { sucursales, sucursal, elegir, error } = useSucursalTablero(slugRestaurante);
  if (!sucursal) {
    return (
      <>
        <h1 className={estilos.titulo}>{titulo}</h1>
        {error && <p role="alert">{mensajeDeError(error, 'No se pudieron cargar las sucursales.')}</p>}
        {sucursales && sucursales.length === 0 ? <p>No tienes sucursales activas.</p> : !error && <p>Cargando…</p>}
      </>
    );
  }
  return (
    <VistaSucursal
      key={sucursal.slug}
      slugRestaurante={slugRestaurante}
      sucursal={sucursal.slug}
      titulo={titulo}
      vista={vista}
      selector={<SelectorSucursalTablero sucursales={sucursales ?? []} valor={sucursal.slug} onCambiar={elegir} />}
    >
      {children(sucursal.slug)}
    </VistaSucursal>
  );
}

type PropsSucursal = {
  slugRestaurante: string;
  sucursal: string;
  titulo: string;
  vista: Vista;
  selector: ReactNode;
  children: ReactNode;
};

function VistaSucursal({ slugRestaurante, sucursal, titulo, vista, selector, children }: PropsSucursal) {
  const sonido = useAlertaSonora();
  const { conectado } = useTiempoRealTablero({
    slug: slugRestaurante,
    sucursal,
    vista,
    // Sólo un pedido nuevo suena, y sólo con el sonido activado (RF-22).
    alAvisar: (tipo) => {
      if (tipo === 'nuevo') sonido.sonar();
    },
  });
  return (
    <>
      <BarraTablero
        titulo={titulo}
        selector={selector}
        sonidoActivado={sonido.activado}
        onAlternarSonido={sonido.alternar}
        conectado={conectado}
      />
      {children}
    </>
  );
}
