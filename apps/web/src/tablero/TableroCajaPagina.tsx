import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useState } from 'react';
import { useOutletContext } from 'react-router';
import type { Rol } from '../api/auth';
import { mensajeDeError } from '../menu/mensajeError';
import { formatearPrecio } from '../menu/precio';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import {
  cancelarPedido,
  claveTablero,
  entregar,
  marcarPagado,
  obtenerCaja,
  reimprimir,
  type EstacionReimpresion,
  type MotivoCancelacion,
  type PedidoCaja as Pedido,
} from './apiTablero';
import { DialogoCancelacion } from './DialogoCancelacion';
import { DialogoCobro } from './DialogoCobro';
import { PedidoCaja } from './PedidoCaja';
import { avisoReimpresion, mensajeDeAccion, mensajeDeReimpresion } from './presentacion';
import estilos from './TableroPagina.module.css';
import { VistaTablero } from './VistaTablero';

export const ROLES_CAJA: Rol[] = ['administrador_general', 'administrador_sucursal', 'cajero'];
export const VACIO_CAJA = 'No hay pedidos activos';

type AccionCaja = 'pago' | 'entrega';

/** `devolver`: total a devolver al cliente cuando el pedido ya estaba cobrado al cancelarse. */
type AvisoCancelacion = { numero: number; telefono: string; avisoEnviado: boolean; devolver?: number };

/** Texto del aviso tras cancelar (018/RF-12); con el pedido cobrado añade la devolución (018/RF-03). */
export function textoAvisoCancelacion({ numero, telefono, avisoEnviado, devolver }: AvisoCancelacion) {
  const base = avisoEnviado
    ? `Pedido #${numero} cancelado. Se avisó al cliente.`
    : `Pedido #${numero} cancelado. No se pudo avisar al cliente: llámale al ${telefono}.`;
  return devolver === undefined ? base : `${base} Devuelve ${formatearPrecio(devolver)} al cliente.`;
}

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

export function PedidosCaja({ slugRestaurante, sucursal }: { slugRestaurante: string; sucursal: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const clave = claveTablero('caja', slugRestaurante, sucursal);
  const [errorAccion, setErrorAccion] = useState<{ id: string; mensaje: string } | null>(null);
  // Aviso de reimpresión aceptada, sólo en su pedido (030/RF-12).
  const [avisoAccion, setAvisoAccion] = useState<{ id: string; aviso: string } | null>(null);
  const empezarAccion = useCallback(() => {
    setErrorAccion(null);
    setAvisoAccion(null);
  }, []);
  const [porCobrar, setPorCobrar] = useState<Pedido | null>(null);
  const cancelarCobro = useCallback(() => setPorCobrar(null), []);
  // Sólo el id: el pedido del diálogo se deriva de la lista viva, así que un cobro o una cancelación de otra caja
  // se reflejan en él (018/RF-03) y, si el pedido desaparece, el diálogo se cierra.
  const [idPorCancelar, setIdPorCancelar] = useState<string | null>(null);
  const [aviso, setAviso] = useState<AvisoCancelacion | null>(null);
  const volverDeCancelar = useCallback(() => setIdPorCancelar(null), []);

  const tablero = useQuery({ queryKey: clave, queryFn: () => obtenerCaja(token, slugRestaurante, sucursal) });

  const accion = useMutation({
    mutationFn: ({ id, tipo }: { id: string; tipo: AccionCaja }) =>
      (tipo === 'pago' ? marcarPagado : entregar)(token, slugRestaurante, sucursal, id),
    onMutate: empezarAccion,
    onError: (e, { id }) => setErrorAccion({ id, mensaje: mensajeDeAccion(e) }),
    onSettled: () => consultas.invalidateQueries({ queryKey: clave }),
  });

  const cancelacion = useMutation({
    mutationFn: ({ pedido, motivo, detalle }: { pedido: Pedido; motivo: MotivoCancelacion; detalle: string | null }) =>
      cancelarPedido(token, slugRestaurante, sucursal, pedido.id, { motivo, detalle }),
    onMutate: empezarAccion,
    onSuccess: (respuesta, { pedido }) =>
      setAviso({
        numero: pedido.numero,
        telefono: pedido.telefonoCliente,
        avisoEnviado: respuesta.avisoEnviado,
        devolver: respuesta.pagado ? pedido.total : undefined,
      }),
    onError: (e, { pedido }) => setErrorAccion({ id: pedido.id, mensaje: mensajeDeAccion(e) }),
    onSettled: () => {
      setIdPorCancelar(null);
      return consultas.invalidateQueries({ queryKey: clave });
    },
  });

  // Reimprimir no cambia el pedido: no invalida el tablero (030/RF-12, RF-13).
  const reimpresion = useMutation({
    mutationFn: ({ id, estacion }: { id: string; estacion: EstacionReimpresion }) =>
      reimprimir(token, slugRestaurante, sucursal, id, estacion),
    onMutate: empezarAccion,
    onSuccess: (respuesta, { id }) => setAvisoAccion({ id, aviso: avisoReimpresion(respuesta.estacion) }),
    onError: (e, { id }) => setErrorAccion({ id, mensaje: mensajeDeReimpresion(e) }),
  });

  const pedidos = tablero.data?.pedidos;
  const porCancelar = idPorCancelar === null ? undefined : pedidos?.find((p) => p.id === idPorCancelar);
  useEffect(() => {
    if (errorAccion && pedidos && !pedidos.some((p) => p.id === errorAccion.id)) setErrorAccion(null);
  }, [pedidos, errorAccion]);
  useEffect(() => {
    if (idPorCancelar !== null && pedidos && !pedidos.some((p) => p.id === idPorCancelar)) setIdPorCancelar(null);
  }, [pedidos, idPorCancelar]);

  useEffect(() => {
    if (avisoAccion && pedidos && !pedidos.some((p) => p.id === avisoAccion.id)) setAvisoAccion(null);
  }, [pedidos, avisoAccion]);

  const avisoCancelacion = aviso && (
    <div role="status" className={estilos.avisoCancelacion}>
      <span>{textoAvisoCancelacion(aviso)}</span>
      <button type="button" className={estilos.cerrarAviso} aria-label="Cerrar aviso" onClick={() => setAviso(null)}>
        ✕
      </button>
    </div>
  );

  if (tablero.isPending) return <p>Cargando…</p>;
  if (tablero.isError) return <p role="alert">{mensajeDeError(tablero.error, 'No se pudo cargar el tablero.')}</p>;
  if (tablero.data.pedidos.length === 0) {
    return (
      <>
        {avisoCancelacion}
        <p className={estilos.vacio}>{VACIO_CAJA}</p>
      </>
    );
  }

  return (
    <>
      {avisoCancelacion}
      <div className={estilos.rejilla}>
        {tablero.data.pedidos.map((pedido) => (
          <PedidoCaja
            key={pedido.id}
            pedido={pedido}
            zonaHoraria={tablero.data.zonaHoraria}
            ocupado={
              (accion.isPending && accion.variables?.id === pedido.id) ||
              (cancelacion.isPending && cancelacion.variables?.pedido.id === pedido.id) ||
              (reimpresion.isPending && reimpresion.variables?.id === pedido.id)
            }
            error={errorAccion?.id === pedido.id ? errorAccion.mensaje : undefined}
            aviso={avisoAccion?.id === pedido.id ? avisoAccion.aviso : undefined}
            onReimprimir={(estacion) => reimpresion.mutate({ id: pedido.id, estacion })}
            onCobrar={() => setPorCobrar(pedido)}
            onEntregar={() => accion.mutate({ id: pedido.id, tipo: 'entrega' })}
            onCancelar={() => setIdPorCancelar(pedido.id)}
          />
        ))}
      </div>
      {porCancelar && (
        <DialogoCancelacion
          numero={porCancelar.numero}
          total={porCancelar.total}
          pagado={porCancelar.pagado}
          enviando={cancelacion.isPending}
          onVolver={volverDeCancelar}
          onConfirmar={(motivo, detalle) => cancelacion.mutate({ pedido: porCancelar, motivo, detalle })}
        />
      )}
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
