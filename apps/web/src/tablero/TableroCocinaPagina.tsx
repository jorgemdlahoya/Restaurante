import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useState } from 'react';
import { useOutletContext } from 'react-router';
import type { Rol } from '../api/auth';
import { mensajeDeError } from '../menu/mensajeError';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { claveTablero, iniciarPreparacion, marcarLista, obtenerCocina, reimprimir } from './apiTablero';
import { avisoReimpresion, mensajeDeAccion, mensajeDeReimpresion } from './presentacion';
import estilos from './TableroPagina.module.css';
import { TarjetaCocina, type AccionCocina } from './TarjetaCocina';
import { useReloj } from './useReloj';
import { VistaTablero } from './VistaTablero';

export const ROLES_COCINA: Rol[] = ['administrador_general', 'administrador_sucursal', 'cocinero'];
export const VACIO_COCINA = 'No hay pedidos por preparar';

/** `/r/{slug}/tablero/cocina`: pedidos por preparar de una sucursal (RF-04, RF-05, RF-09). */
export function TableroCocinaPagina() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={ROLES_COCINA} slug={identidad.slug}>
      <MarcoRestaurante identidad={identidad} sinSelectorSucursal>
        <VistaTablero slugRestaurante={identidad.slug} titulo="Cocina" vista="cocina">
          {(sucursal) => <PedidosCocina slugRestaurante={identidad.slug} sucursal={sucursal} />}
        </VistaTablero>
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

export function PedidosCocina({ slugRestaurante, sucursal }: { slugRestaurante: string; sucursal: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const clave = claveTablero('cocina', slugRestaurante, sucursal);
  const ahora = useReloj(30_000);
  const [errorAccion, setErrorAccion] = useState<{ id: string; mensaje: string } | null>(null);
  // Aviso de reimpresión aceptada, sólo en su pedido (030/RF-12).
  const [avisoAccion, setAvisoAccion] = useState<{ id: string; aviso: string } | null>(null);
  const empezarAccion = useCallback(() => {
    setErrorAccion(null);
    setAvisoAccion(null);
  }, []);

  const tablero = useQuery({ queryKey: clave, queryFn: () => obtenerCocina(token, slugRestaurante, sucursal) });

  const accion = useMutation({
    mutationFn: ({ id, tipo }: { id: string; tipo: AccionCocina }) =>
      (tipo === 'preparacion' ? iniciarPreparacion : marcarLista)(token, slugRestaurante, sucursal, id),
    onMutate: empezarAccion,
    onError: (e, { id }) => setErrorAccion({ id, mensaje: mensajeDeAccion(e) }),
    onSettled: () => consultas.invalidateQueries({ queryKey: clave }),
  });

  // Cocina reimprime su comanda directamente; no cambia el pedido ni recarga el tablero (030/RF-17).
  const reimpresion = useMutation({
    mutationFn: ({ id }: { id: string }) => reimprimir(token, slugRestaurante, sucursal, id, 'Cocina'),
    onMutate: empezarAccion,
    onSuccess: (respuesta, { id }) => setAvisoAccion({ id, aviso: avisoReimpresion(respuesta.estacion) }),
    onError: (e, { id }) => setErrorAccion({ id, mensaje: mensajeDeReimpresion(e) }),
  });

  // Si el pedido con error o aviso desaparece del tablero, el mensaje deja de tener sentido.
  const pedidos = tablero.data?.pedidos;
  useEffect(() => {
    if (errorAccion && pedidos && !pedidos.some((p) => p.id === errorAccion.id)) setErrorAccion(null);
  }, [pedidos, errorAccion]);
  useEffect(() => {
    if (avisoAccion && pedidos && !pedidos.some((p) => p.id === avisoAccion.id)) setAvisoAccion(null);
  }, [pedidos, avisoAccion]);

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
          ocupado={
            (accion.isPending && accion.variables?.id === pedido.id) ||
            (reimpresion.isPending && reimpresion.variables?.id === pedido.id)
          }
          error={errorAccion?.id === pedido.id ? errorAccion.mensaje : undefined}
          aviso={avisoAccion?.id === pedido.id ? avisoAccion.aviso : undefined}
          onAccion={(tipo) => accion.mutate({ id: pedido.id, tipo })}
          onReimprimir={() => reimpresion.mutate({ id: pedido.id })}
        />
      ))}
    </div>
  );
}
