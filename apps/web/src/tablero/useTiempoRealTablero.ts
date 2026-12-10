import { HubConnectionBuilder } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { notificarSesionInvalida, urlApi } from '../api/cliente';
import { useSesion } from '../sesion/ProveedorSesion';
import { claveTablero, type VistaTablero } from './apiTablero';
import { crearLoggerSignalR } from './loggerSignalR';

export type TipoAviso = 'nuevo' | 'actualizado';

type Opciones = {
  slug: string;
  sucursal: string;
  vista: VistaTablero;
  alAvisar: (tipo: TipoAviso) => void;
};

// Pauta de reintento (RF-21): 0, 2, 5 y 10 s y después cada 30 s, sin rendirse nunca.
const PAUTA_MS = [0, 2_000, 5_000, 10_000];
const RETARDO_FINAL_MS = 30_000;
const retardo = (intento: number) => PAUTA_MS[intento] ?? RETARDO_FINAL_MS;

// El cliente real envuelve el HttpError de la negociación en FailedToNegotiateWithServerError, sin
// `statusCode`: el 401 sólo sobrevive en el texto ("...: Status code '401'").
const esNoAutorizado = (error: unknown) => {
  if (!error || typeof error !== 'object') return false;
  const { statusCode, message } = error as { statusCode?: number; message?: unknown };
  return statusCode === 401 || (typeof message === 'string' && /Status code '401'/.test(message));
};

/**
 * Conexión SignalR al tablero de una sucursal (RF-21). Cada aviso `PedidoCambio` invalida la consulta de la
 * vista y llama a `alAvisar`; al recuperar la conexión (reconexión automática o `start()` tras un cierre)
 * se invalida de nuevo para no perder los pedidos confirmados durante la caída.
 */
export function useTiempoRealTablero({ slug, sucursal, vista, alAvisar }: Opciones): { conectado: boolean } {
  const { sesion } = useSesion();
  const token = sesion?.token;
  const clienteConsultas = useQueryClient();
  const [conectado, setConectado] = useState(false);

  // El aviso y el token cambian sin que deba reabrirse la conexión.
  const alAvisarRef = useRef(alAvisar);
  alAvisarRef.current = alAvisar;
  const tokenRef = useRef(token);
  tokenRef.current = token;
  const hayToken = Boolean(token);

  useEffect(() => {
    if (!hayToken) return;
    let activo = true;
    let temporizador: ReturnType<typeof setTimeout> | undefined;
    let huboCaida = false;

    const invalidar = () => clienteConsultas.invalidateQueries({ queryKey: claveTablero(vista, slug, sucursal) });

    const url = urlApi(`/api/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(sucursal)}/tablero/tiempo-real`);
    const conexion = new HubConnectionBuilder()
      .withUrl(url, { accessTokenFactory: () => tokenRef.current ?? '' })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: ({ previousRetryCount, retryReason }) => {
          // Token vencido (p. ej. durante la noche): reintentar no sirve. `null` cierra la conexión sin error,
          // por eso `activo = false` evita que `onclose` la reinicie.
          if (activo && esNoAutorizado(retryReason)) {
            activo = false;
            notificarSesionInvalida();
            return null;
          }
          return retardo(previousRetryCount);
        },
      })
      .configureLogging(crearLoggerSignalR())
      .build();

    conexion.on('PedidoCambio', (aviso: { pedidoId: string; tipo: TipoAviso }) => {
      invalidar();
      alAvisarRef.current(aviso.tipo);
    });
    conexion.onreconnecting(() => {
      if (!activo) return;
      huboCaida = true;
      setConectado(false);
    });
    conexion.onreconnected(() => {
      if (!activo) return;
      huboCaida = false;
      setConectado(true);
      invalidar();
    });
    // Si la reconexión automática se agotara o la conexión se cerrara, se reinicia con la misma pauta.
    conexion.onclose((error) => {
      if (!activo) return;
      huboCaida = true;
      setConectado(false);
      if (esNoAutorizado(error)) {
        activo = false;
        notificarSesionInvalida();
        return;
      }
      void iniciar(0);
    });

    async function iniciar(intento: number): Promise<void> {
      if (!activo) return;
      try {
        await conexion.start();
      } catch (error) {
        if (!activo) return;
        if (esNoAutorizado(error)) {
          activo = false;
          notificarSesionInvalida();
          return;
        }
        huboCaida = true;
        temporizador = setTimeout(() => void iniciar(intento + 1), retardo(intento));
        return;
      }
      if (!activo) return;
      setConectado(true);
      // También tras el primer start(): un pedido confirmado mientras se negociaba la conexión no llegó por
      // aviso (la conexión aún no estaba en el grupo) ni estaba en la lista ya leída.
      huboCaida = false;
      invalidar();
    }

    void iniciar(0);

    return () => {
      activo = false;
      if (temporizador) clearTimeout(temporizador);
      setConectado(false);
      void conexion.stop();
    };
  }, [slug, sucursal, vista, hayToken, clienteConsultas]);

  return { conectado };
}
