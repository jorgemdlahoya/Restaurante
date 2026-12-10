import { expect, type Page, type WebSocketRoute } from '@playwright/test';

// Hub de SignalR simulado para el tablero (feature 017): la negociación por page.route y el servidor
// WebSocket por page.routeWebSocket, con el protocolo JSON de SignalR (mensajes separados por \x1e).

const SEPARADOR = '\x1e';

export async function simularHub(page: Page, slug: string, sucursal: string) {
  let cortado = false;
  let actual: WebSocketRoute | null = null;
  let conexiones = 0;
  const base = `/api/r/${slug}/s/${sucursal}/tablero/tiempo-real`;

  await page.route(new RegExp(`${base}/negotiate`), (route) => {
    if (cortado) return route.fulfill({ status: 503, body: '' });
    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        negotiateVersion: 1,
        connectionId: `c${conexiones + 1}`,
        connectionToken: `t${conexiones + 1}`,
        availableTransports: [{ transport: 'WebSockets', transferFormats: ['Text', 'Binary'] }],
      }),
    });
  });

  await page.routeWebSocket(new RegExp(`${base}\\?`), (ws) => {
    if (cortado) {
      void ws.close({ code: 1011, reason: 'Sin servicio' });
      return;
    }
    ws.onMessage((mensaje) => {
      const texto = typeof mensaje === 'string' ? mensaje : mensaje.toString();
      for (const marco of texto.split(SEPARADOR).filter(Boolean)) {
        const datos = JSON.parse(marco) as { protocol?: string; type?: number };
        // Saludo del cliente: se acepta y la conexión queda lista.
        if (datos.protocol) {
          ws.send(`{}${SEPARADOR}`);
          actual = ws;
          conexiones += 1;
        }
      }
    });
  });

  const esperarConexion = () => expect.poll(() => actual !== null, { timeout: 15_000 }).toBe(true);

  return {
    /** Número de conexiones establecidas (sube al reconectar). */
    conexiones: () => conexiones,
    /** Envía `PedidoCambio` al cliente conectado. */
    async emitir(pedidoId: string, tipo: 'nuevo' | 'actualizado') {
      await esperarConexion();
      actual!.send(`${JSON.stringify({ type: 1, target: 'PedidoCambio', arguments: [{ pedidoId, tipo }] })}${SEPARADOR}`);
    },
    /** Corta la conexión y rechaza las reconexiones hasta `restaurar()`. */
    async cortar() {
      await esperarConexion();
      cortado = true;
      const ws = actual!;
      actual = null;
      await ws.close({ code: 1011, reason: 'Caída' });
    },
    /** Vuelve a aceptar conexiones; el cliente reconecta con su pauta de reintento. */
    restaurar() {
      cortado = false;
    },
  };
}
