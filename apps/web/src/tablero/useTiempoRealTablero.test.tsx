import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { alSesionInvalida } from '../api/cliente';
import { claveTablero } from './apiTablero';
import { useTiempoRealTablero } from './useTiempoRealTablero';

type Doble = {
  url: string;
  opciones: { accessTokenFactory: () => string };
  pauta: {
    nextRetryDelayInMilliseconds: (c: { previousRetryCount: number; retryReason?: Error }) => number | null;
  };
  manejadores: Record<string, (...a: unknown[]) => void>;
  reconectando: (() => void)[];
  reconectado: (() => void)[];
  cerrado: ((error?: Error) => void)[];
  start: ReturnType<typeof vi.fn>;
  stop: ReturnType<typeof vi.fn>;
};
/** Lo que lanza el cliente real: sin `statusCode`, con el 401 sólo en el texto. */
function errorNegociacion401() {
  const e = new Error("Failed to complete negotiation with the server: Error: Unauthorized: Status code '401'");
  (e as Error & { errorType: string }).errorType = 'FailedToNegotiateWithServerError';
  return e;
}
const conexiones: Doble[] = [];
let fallosDeInicio: unknown[] = [];

vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    private doble = { manejadores: {}, reconectando: [], reconectado: [], cerrado: [] } as unknown as Doble;
    withUrl(url: string, opciones: Doble['opciones']) {
      this.doble.url = url;
      this.doble.opciones = opciones;
      return this;
    }
    withAutomaticReconnect(pauta: Doble['pauta']) {
      this.doble.pauta = pauta;
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      const d = this.doble;
      d.start = vi.fn(async () => {
        const fallo = fallosDeInicio.shift();
        if (fallo) throw fallo;
      });
      d.stop = vi.fn(async () => {});
      conexiones.push(d);
      return {
        on: (n: string, f: (...a: unknown[]) => void) => (d.manejadores[n] = f),
        onreconnecting: (f: () => void) => d.reconectando.push(f),
        onreconnected: (f: () => void) => d.reconectado.push(f),
        onclose: (f: (error?: Error) => void) => d.cerrado.push(f),
        start: d.start,
        stop: d.stop,
      };
    }
  }
  return { HubConnectionBuilder, LogLevel: { Information: 2, Warning: 3, Error: 4 } };
});

vi.mock('../sesion/ProveedorSesion', () => ({
  useSesion: () => ({ sesion: { token: 'tok-1' } }),
}));

function montar(sucursal = 'centro', alAvisar = vi.fn()) {
  const cliente = new QueryClient();
  const invalidar = vi.spyOn(cliente, 'invalidateQueries');
  const envoltorio = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={cliente}>{children}</QueryClientProvider>
  );
  const r = renderHook(
    ({ s }) => useTiempoRealTablero({ slug: 'demo', sucursal: s, vista: 'cocina', alAvisar }),
    { wrapper: envoltorio, initialProps: { s: sucursal } },
  );
  return { ...r, invalidar, alAvisar };
}

const vaciar = () => act(async () => {});

describe('useTiempoRealTablero', () => {
  beforeEach(() => {
    conexiones.length = 0;
    fallosDeInicio = [];
    vi.useFakeTimers();
  });
  afterEach(() => vi.useRealTimers());

  it('017/RF-21: un aviso invalida la consulta de la vista y llama a alAvisar con el tipo', async () => {
    const { invalidar, alAvisar, result } = montar();
    await vaciar();
    expect(conexiones[0].url).toBe('/api/r/demo/s/centro/tablero/tiempo-real');
    expect(conexiones[0].opciones.accessTokenFactory()).toBe('tok-1');
    expect(result.current.conectado).toBe(true);
    invalidar.mockClear();
    act(() => conexiones[0].manejadores.PedidoCambio({ pedidoId: 'p1', tipo: 'nuevo' }));
    expect(invalidar).toHaveBeenCalledWith({ queryKey: claveTablero('cocina', 'demo', 'centro') });
    expect(alAvisar).toHaveBeenCalledWith('nuevo');
  });

  it('017/RF-21: al conectar por primera vez invalida la consulta para no perder pedidos confirmados mientras se conectaba', async () => {
    const { invalidar } = montar();
    await vaciar();
    expect(conexiones[0].start).toHaveBeenCalledTimes(1);
    expect(invalidar).toHaveBeenCalledWith({ queryKey: claveTablero('cocina', 'demo', 'centro') });
  });

  it('017/RF-21: al reconectar invalida la consulta', async () => {
    const { invalidar } = montar();
    await vaciar();
    invalidar.mockClear();
    act(() => conexiones[0].reconectado.forEach((f) => f()));
    expect(invalidar).toHaveBeenCalledWith({ queryKey: claveTablero('cocina', 'demo', 'centro') });
  });

  it('017/RF-21: conectado es false mientras se reconecta', async () => {
    const { result } = montar();
    await vaciar();
    act(() => conexiones[0].reconectando.forEach((f) => f()));
    expect(result.current.conectado).toBe(false);
    act(() => conexiones[0].reconectado.forEach((f) => f()));
    expect(result.current.conectado).toBe(true);
  });

  it('017/RF-21: la pauta de reintento sigue cada 30 s sin rendirse y reinicia tras un cierre', async () => {
    const { result, invalidar } = montar();
    await vaciar();
    const siguiente = (n: number) => conexiones[0].pauta.nextRetryDelayInMilliseconds({ previousRetryCount: n });
    expect([0, 1, 2, 3, 4, 5, 500].map(siguiente)).toEqual([0, 2000, 5000, 10000, 30000, 30000, 30000]);

    invalidar.mockClear();
    fallosDeInicio = [new Error('red')];
    await act(async () => conexiones[0].cerrado.forEach((f) => f()));
    expect(result.current.conectado).toBe(false);
    expect(conexiones[0].start).toHaveBeenCalledTimes(2);
    expect(result.current.conectado).toBe(false);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(2000);
    });
    expect(conexiones[0].start).toHaveBeenCalledTimes(3);
    expect(result.current.conectado).toBe(true);
    expect(invalidar).toHaveBeenCalledWith({ queryKey: claveTablero('cocina', 'demo', 'centro') });
  });

  it('017/RF-21: un 401 en la negociación marca la sesión como inválida', async () => {
    const aviso = vi.fn();
    const cancelar = alSesionInvalida(aviso);
    fallosDeInicio = [errorNegociacion401()];
    montar();
    await vaciar();
    expect(aviso).toHaveBeenCalledTimes(1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60000);
    });
    expect(conexiones[0].start).toHaveBeenCalledTimes(1);
    cancelar();
  });

  it('017/RF-21: un 401 al reconectar marca la sesión como inválida y deja de reintentar', async () => {
    const aviso = vi.fn();
    const cancelar = alSesionInvalida(aviso);
    montar();
    await vaciar();
    // Reconexión automática: la pauta recibe el 401 real como retryReason, devuelve null y avisa una vez.
    const pauta = conexiones[0].pauta.nextRetryDelayInMilliseconds;
    expect(pauta({ previousRetryCount: 2, retryReason: errorNegociacion401() })).toBeNull();
    expect(aviso).toHaveBeenCalledTimes(1);
    // El cliente cierra entonces sin error: no debe reiniciarse.
    await act(async () => conexiones[0].cerrado.forEach((f) => f(undefined)));
    expect(aviso).toHaveBeenCalledTimes(1);
    // Cierre con 401 como error de onclose en otra conexión.
    await act(async () => conexiones[0].cerrado.forEach((f) => f(errorNegociacion401())));
    expect(aviso).toHaveBeenCalledTimes(1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60000);
    });
    expect(conexiones[0].start).toHaveBeenCalledTimes(1);

    // Reinicio tras un cierre normal que falla con 401.
    aviso.mockClear();
    const otra = montar('norte');
    await vaciar();
    const n = conexiones.length - 1;
    fallosDeInicio = [errorNegociacion401()];
    await act(async () => conexiones[n].cerrado.forEach((f) => f(undefined)));
    expect(aviso).toHaveBeenCalledTimes(1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(60000);
    });
    expect(conexiones[n].start).toHaveBeenCalledTimes(2);
    otra.unmount();
    cancelar();
  });

  it('017/RF-21: detiene la conexión al desmontar y al cambiar de sucursal', async () => {
    const { rerender, unmount } = montar();
    await vaciar();
    rerender({ s: 'norte' });
    await vaciar();
    expect(conexiones[0].stop).toHaveBeenCalled();
    expect(conexiones[1].url).toContain('/s/norte/');
    unmount();
    expect(conexiones[1].stop).toHaveBeenCalled();
  });
});
