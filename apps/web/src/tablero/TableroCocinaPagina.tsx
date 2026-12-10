import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState, type ReactNode } from 'react';
import { useOutletContext } from 'react-router';
import type { Rol } from '../api/auth';
import { mensajeDeError } from '../menu/mensajeError';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { claveTablero, iniciarPreparacion, marcarLista, obtenerCocina } from './apiTablero';
import { BarraTablero } from './BarraTablero';
import { mensajeDeAccion } from './presentacion';
import { SelectorSucursalTablero } from './SelectorSucursalTablero';
import estilos from './TableroPagina.module.css';
import { TarjetaCocina, type AccionCocina } from './TarjetaCocina';
import { useAlertaSonora } from './useAlertaSonora';
import { useSucursalTablero } from './useSucursalTablero';
import { useTiempoRealTablero } from './useTiempoRealTablero';
import { useReloj } from './useReloj';

export const ROLES_COCINA: Rol[] = ['administrador_general', 'administrador_sucursal', 'cocinero'];
export const VACIO_COCINA = 'No hay pedidos por preparar';

/** `/r/{slug}/tablero/cocina`: pedidos por preparar de una sucursal (RF-04, RF-05, RF-09). */
export function TableroCocinaPagina() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={ROLES_COCINA} slug={identidad.slug}>
      <MarcoRestaurante identidad={identidad} sinSelectorSucursal>
        <Cocina slugRestaurante={identidad.slug} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function Cocina({ slugRestaurante }: { slugRestaurante: string }) {
  const { sucursales, sucursal, elegir, error } = useSucursalTablero(slugRestaurante);
  if (!sucursal) {
    return (
      <>
        <h1 className={estilos.titulo}>Cocina</h1>
        {error && <p role="alert">{mensajeDeError(error, 'No se pudieron cargar las sucursales.')}</p>}
        {sucursales && sucursales.length === 0 ? <p>No tienes sucursales activas.</p> : !error && <p>Cargando…</p>}
      </>
    );
  }
  // Cambiar de sucursal monta de nuevo la vista: cierra la conexión anterior y abre la de la nueva.
  return (
    <VistaCocina
      key={sucursal.slug}
      slugRestaurante={slugRestaurante}
      sucursal={sucursal.slug}
      selector={<SelectorSucursalTablero sucursales={sucursales ?? []} valor={sucursal.slug} onCambiar={elegir} />}
    />
  );
}

function VistaCocina({ slugRestaurante, sucursal, selector }: { slugRestaurante: string; sucursal: string; selector: ReactNode }) {
  const sonido = useAlertaSonora();
  // Un pedido nuevo suena si el sonido está activado (RF-22).
  const { conectado } = useTiempoRealTablero({
    slug: slugRestaurante,
    sucursal,
    vista: 'cocina',
    alAvisar: (tipo) => {
      if (tipo === 'nuevo') sonido.sonar();
    },
  });
  return (
    <>
      <BarraTablero
        titulo="Cocina"
        selector={selector}
        sonidoActivado={sonido.activado}
        onAlternarSonido={sonido.alternar}
        conectado={conectado}
      />
      <PedidosCocina slugRestaurante={slugRestaurante} sucursal={sucursal} />
    </>
  );
}

function PedidosCocina({ slugRestaurante, sucursal }: { slugRestaurante: string; sucursal: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const clave = claveTablero('cocina', slugRestaurante, sucursal);
  const ahora = useReloj(30_000);
  const [errorAccion, setErrorAccion] = useState<{ id: string; mensaje: string } | null>(null);

  const tablero = useQuery({ queryKey: clave, queryFn: () => obtenerCocina(token, slugRestaurante, sucursal) });

  const accion = useMutation({
    mutationFn: ({ id, tipo }: { id: string; tipo: AccionCocina }) =>
      (tipo === 'preparacion' ? iniciarPreparacion : marcarLista)(token, slugRestaurante, sucursal, id),
    onMutate: () => setErrorAccion(null),
    onError: (e, { id }) => setErrorAccion({ id, mensaje: mensajeDeAccion(e) }),
    onSettled: () => consultas.invalidateQueries({ queryKey: clave }),
  });

  // Si el pedido con error desaparece del tablero, el mensaje deja de tener sentido.
  const pedidos = tablero.data?.pedidos;
  useEffect(() => {
    if (errorAccion && pedidos && !pedidos.some((p) => p.id === errorAccion.id)) setErrorAccion(null);
  }, [pedidos, errorAccion]);

  if (tablero.isPending) return <p>Cargando…</p>;
  if (tablero.isError) return <p role="alert">{mensajeDeError(tablero.error, 'No se pudo cargar el tablero.')}</p>;
  if (tablero.data.pedidos.length === 0) return <p className={estilos.vacio}>{VACIO_COCINA}</p>;

  return (
    <div className={estilos.rejilla}>
      {tablero.data.pedidos.map((pedido) => (
        <TarjetaCocina
          key={pedido.id}
          pedido={pedido}
          zonaHoraria={tablero.data.zonaHoraria}
          ahora={ahora}
          ocupado={accion.isPending && accion.variables?.id === pedido.id}
          error={errorAccion?.id === pedido.id ? errorAccion.mensaje : undefined}
          onAccion={(tipo) => accion.mutate({ id: pedido.id, tipo })}
        />
      ))}
    </div>
  );
}
