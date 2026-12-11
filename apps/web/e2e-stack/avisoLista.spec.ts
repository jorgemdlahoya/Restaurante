import { test, expect, type Browser, type Page } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 020 contra el sistema levantado: al marcar "Lista" la API envía el WhatsApp de orden
// lista. El enviador provisional siempre lo da por enviado, así que Caja muestra "Lista para entregar" sin la
// etiqueta de vocear y `GET …/tablero/caja` devuelve `avisoListaFallido: false`. Necesita la API con
// WHATSAPP_MODO_PRUEBAS=true (el código de confirmación se muestra en la página).

const ETIQUETA_VOCEAR = '⚠ No se pudo avisar por WhatsApp — vocear al cliente';

/** Crea el restaurante con una bebida, abre Cocina y Caja con la misma sesión, y deja el pedido #1 Lista. */
async function prepararPedidoLista(page: Page, browser: Browser, prefijo: string) {
  const { slug } = await crearRestauranteConSucursalAbierta(page, prefijo);
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Bebidas', '1');
  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Agua de jamaica', '33.33');

  const cocina = page;
  await cocina.goto(`/r/${slug}/tablero/cocina`);
  await expect(cocina.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();
  await expect(cocina.getByText('No hay pedidos por preparar')).toBeVisible();

  // La sesión vive en sessionStorage (por pestaña): se copia a la segunda página antes de que cargue.
  const sesion = await cocina.evaluate(() => JSON.stringify(Object.entries(sessionStorage)));
  const caja = await cocina.context().newPage();
  await caja.addInitScript((volcado) => {
    for (const [clave, valor] of JSON.parse(volcado) as [string, string][]) {
      if (!clave.startsWith('tablero.')) sessionStorage.setItem(clave, valor);
    }
  }, sesion);
  await caja.goto(`/r/${slug}/tablero/caja`);
  await expect(caja.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  await expect(caja.getByText('No hay pedidos activos')).toBeVisible();
  for (const tablero of [cocina, caja]) {
    await expect(tablero.getByRole('button', { name: 'Activar sonido' })).toBeVisible();
    await expect(tablero.getByText('Sin conexión en tiempo real. Reconectando…')).toHaveCount(0);
  }

  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    await enviarPedido(cliente, 'José Ñúñez', '55 1234 5678');
    await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();
    await confirmarPedidoConCodigo(cliente, 1);
  } finally {
    await contexto.close();
  }

  const tarjetaCocina = cocina.getByRole('article', { name: 'Pedido #1', exact: true });
  const tarjetaCaja = caja.getByRole('article', { name: 'Pedido #1', exact: true });
  await expect(tarjetaCocina).toBeVisible({ timeout: 10_000 });
  await expect(tarjetaCaja).toBeVisible({ timeout: 10_000 });

  await tarjetaCocina.getByRole('button', { name: 'Iniciar preparación' }).click();
  await expect(tarjetaCaja).toContainText('En preparación');
  await tarjetaCocina.getByRole('button', { name: 'Lista' }).click();
  await expect(tarjetaCaja).toContainText('Lista para entregar');
  return { slug, caja, tarjetaCaja };
}

test('020/RF-01: Cocina marca Lista y el pedido queda Lista para entregar en Caja sin aviso fallido', async ({
  page,
  browser,
}) => {
  const { caja, tarjetaCaja } = await prepararPedidoLista(page, browser, 'e2e-aviso-ui');

  await expect(tarjetaCaja).toContainText('Lista para entregar');
  await expect(tarjetaCaja.getByText(ETIQUETA_VOCEAR)).toHaveCount(0);

  // Tras recargar Caja con lo guardado en el servidor, sigue sin la etiqueta.
  await caja.reload();
  const recargada = caja.getByRole('article', { name: 'Pedido #1', exact: true });
  await expect(recargada).toContainText('Lista para entregar');
  await expect(recargada.getByText(ETIQUETA_VOCEAR)).toHaveCount(0);
});

test('020/RF-06: GET tablero/caja devuelve avisoListaFallido false tras marcar Lista', async ({ page, browser }) => {
  const { slug, caja } = await prepararPedidoLista(page, browser, 'e2e-aviso-api');

  // Se lee la respuesta real del servidor que la propia página de Caja pide al cargar.
  const [respuesta] = await Promise.all([
    caja.waitForResponse(
      (r) => r.url().includes(`/api/r/${slug}/s/centro/tablero/caja`) && r.request().method() === 'GET',
    ),
    caja.reload(),
  ]);
  expect(respuesta.status()).toBe(200);
  const cuerpo = (await respuesta.json()) as unknown;
  const pedidos = (Array.isArray(cuerpo) ? cuerpo : ((cuerpo as { pedidos?: unknown[] }).pedidos ?? [])) as {
    numero?: number;
    estado?: string;
    avisoListaFallido?: boolean;
  }[];
  expect(pedidos.length).toBe(1);
  expect(pedidos[0].estado).toBe('ListaParaEntrega');
  expect(pedidos[0].numero).toBe(1);
  expect(pedidos[0].avisoListaFallido).toBe(false);
  await expect(caja.getByText(ETIQUETA_VOCEAR)).toHaveCount(0);
});
