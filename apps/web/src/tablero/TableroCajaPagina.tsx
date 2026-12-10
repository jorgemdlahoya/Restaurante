import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useState } from 'react';
import { useOutletContext } from 'react-router';
import type { Rol } from '../api/auth';
import { mensajeDeError } from '../menu/mensajeError';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { claveTablero, entregar, marcarPagado, obtenerCaja, type PedidoCaja as Pedido } from './apiTablero';
import { DialogoCobro } from './DialogoCobro';
import { PedidoCaja } from './PedidoCaja';
import { mensajeDeAccion } from './presentacion';
import estilos from './TableroPagina.module.css';
import { VistaTablero } from './VistaTablero';

export const ROLES_CAJA: Rol[] = ['administrador_general', 'administrador_sucursal', 'cajero'];
export const VACIO_CAJA = 'No hay pedidos activos';

type AccionCaja = 'pago' | 'entrega';

/** `/r/{slug}/tablero/caja`: pedidos activos de una sucursal para cobrar y entregar (RF-12, RF-16, RF-17). */
export function TableroCajaPagina() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={ROLES_CAJA} slug={identidad.slug}>
      <MarcoRestaurante identidad={identidad} sinSelectorSucursal>
        <VistaTablero slugRestaurante={identidad.slug} titulo="Caja" vista="caja">
          {(sucursal) => <PedidosCaja slugRestaurante={identidad.slug} sucursal={sucursal} />}
        </VistaTablero>
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function PedidosCaja({ slugRestaurante, sucursal }: { slugRestaurante: string; sucursal: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const clave = claveTablero('caja', slugRestaurante, sucursal);
  const [errorAccion, setErrorAccion] = useState<{ id: string; mensaje: string } | null>(null);
  const [porCobrar, setPorCobrar] = useState<Pedido | null>(null);
  const cancelarCobro = useCallback(() => setPorCobrar(null), []);

  const tablero = useQuery({ queryKey: clave, queryFn: () => obtenerCaja(token, slugRestaurante, sucursal) });

  const accion = useMutation({
    mutationFn: ({ id, tipo }: { id: string; tipo: AccionCaja }) =>
      (tipo === 'pago' ? marcarPagado : entregar)(token, slugRestaurante, sucursal, id),
    onMutate: () => setErrorAccion(null),
    onError: (e, { id }) => setErrorAccion({ id, mensaje: mensajeDeAccion(e) }),
    onSettled: () => consultas.invalidateQueries({ queryKey: clave }),
  });

  const pedidos = tablero.data?.pedidos;
  useEffect(() => {
    if (errorAccion && pedidos && !pedidos.some((p) => p.id === errorAccion.id)) setErrorAccion(null);
  }, [pedidos, errorAccion]);

  if (tablero.isPending) return <p>Cargando…</p>;
  if (tablero.isError) return <p role="alert">{mensajeDeError(tablero.error, 'No se pudo cargar el tablero.')}</p>;
  if (tablero.data.pedidos.length === 0) return <p className={estilos.vacio}>{VACIO_CAJA}</p>;

  return (
    <>
      <div className={estilos.rejilla}>
        {tablero.data.pedidos.map((pedido) => (
          <PedidoCaja
            key={pedido.id}
            pedido={pedido}
            zonaHoraria={tablero.data.zonaHoraria}
            ocupado={accion.isPending && accion.variables?.id === pedido.id}
            error={errorAccion?.id === pedido.id ? errorAccion.mensaje : undefined}
            onCobrar={() => setPorCobrar(pedido)}
            onEntregar={() => accion.mutate({ id: pedido.id, tipo: 'entrega' })}
          />
        ))}
      </div>
      {porCobrar && (
        <DialogoCobro
          numero={porCobrar.numero}
          total={porCobrar.total}
          onCancelar={cancelarCobro}
          onConfirmar={() => {
            accion.mutate({ id: porCobrar.id, tipo: 'pago' });
            setPorCobrar(null);
          }}
        />
      )}
    </>
  );
}
