import { test, expect, type Page } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 018 contra el sistema levantado: el cajero cancela un pedido en preparación (desaparece
// de la Cocina abierta en menos de 2 s, RNF-01, y Caja confirma que se avisó al cliente, RF-10) y el cliente cancela
// su pedido antes de verificarlo (nunca llega a Cocina, RF-15). Cada prueba crea su propio restaurante. Necesita la
// API con WHATSAPP_MODO_PRUEBAS=true (el código de confirmación se muestra en la página).

/** Crea el restaurante con una bebida en el menú y abre Cocina en `page`. */
async function prepararRestauranteYCocina(page: Page, prefijo: string) {
  const { slug } = await crearRestauranteConSucursalAbierta(page, prefijo);
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Bebidas', '1');
  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Agua de jamaica', '33.33');

  await page.goto(`/r/${slug}/tablero/cocina`);
  await expect(page.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();
  await expect(page.getByText('No hay pedidos por preparar')).toBeVisible();
  return slug;
}

/** El tablero está montado y conectado en tiempo real (el aviso de desconexión se muestra también al inicio). */
async function esperarTableroConectado(tablero: Page) {
  await expect(tablero.getByRole('button', { name: 'Activar sonido' })).toBeVisible();
  await expect(tablero.getByText('Sin conexión en tiempo real. Reconectando…')).toHaveCount(0);
}

/** El cliente (contexto sin sesión) pide un agua y envía el pedido; queda en `Pedido #1 registrado`. */
async function enviarPedidoDeAgua(cliente: Page, slug: string) {
  await cliente.goto(`/r/${slug}/s/centro`);
  await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
  await cliente.getByRole('button', { name: 'Continuar' }).click();
  await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
  await enviarPedido(cliente, 'José Ñúñez', '55 1234 5678');
  await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();
}

test('018/RF-09: el cajero cancela un pedido En preparación y desaparece de Cocina abierta sin recargar en menos de 2 s; Caja muestra Se avisó al cliente', async ({
  page,
  browser,
}) => {
  const slug = await prepararRestauranteYCocina(page, 'e2e-canc-caja');
  const cocina = page;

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
  for (const tablero of [cocina, caja]) await esperarTableroConectado(tablero);

  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await enviarPedidoDeAgua(cliente, slug);
    await confirmarPedidoConCodigo(cliente, 1);

    const tarjetaCocina = cocina.getByRole('article', { name: 'Pedido #1', exact: true });
    const tarjetaCaja = caja.getByRole('article', { name: 'Pedido #1', exact: true });
    await expect(tarjetaCocina).toBeVisible({ timeout: 10_000 });
    await expect(tarjetaCaja).toBeVisible({ timeout: 10_000 });

    // Cocina inicia la preparación; Caja lo refleja sin recargar.
    await tarjetaCocina.getByRole('button', { name: 'Iniciar preparación' }).click();
    await expect(tarjetaCaja).toContainText('En preparación');
    // La tarjeta sigue en Cocina (en preparación): su desaparición posterior no es trivial.
    await expect(tarjetaCocina).toContainText('En preparación');

    // Caja cancela con un motivo de la lista.
    await tarjetaCaja.getByRole('button', { name: 'Cancelar', exact: true }).click();
    const dialogo = caja.getByRole('dialog', { name: 'Cancelar el pedido #1' });
    await expect(dialogo).toBeVisible();
    await dialogo.getByRole('radio', { name: 'Se agotó un ingrediente' }).check();

    // RNF-01: desaparece de la Cocina ya abierta, sin recargar, en menos de 2 s tras pulsar.
    const inicio = Date.now();
    await dialogo.getByRole('button', { name: 'Sí, cancelar pedido' }).click();
    await expect(tarjetaCocina).toHaveCount(0, { timeout: 10_000 });
    const transcurrido = Date.now() - inicio;
    console.log(`RNF-01: el pedido cancelado salió de Cocina ${transcurrido} ms después de pulsar`);
    expect(transcurrido).toBeLessThan(2000);
    await expect(cocina.getByText('No hay pedidos por preparar')).toBeVisible();

    // RF-10/RF-12: el enviador aceptó el WhatsApp y Caja lo confirma; el pedido sale también de Caja.
    const aviso = caja.getByRole('status').filter({ hasText: 'Pedido #1 cancelado' });
    await expect(aviso.getByText('Pedido #1 cancelado. Se avisó al cliente.', { exact: true })).toBeVisible();
    await expect(aviso.getByRole('button', { name: 'Cerrar aviso' })).toBeVisible();
    await expect(dialogo).toHaveCount(0);
    await expect(tarjetaCaja).toHaveCount(0);
    await expect(caja.getByText('No hay pedidos activos')).toBeVisible();
  } finally {
    await contexto.close();
  }
});

test('018/RF-15: el cliente cancela su pedido antes de verificarlo; nunca aparece en Cocina y la página muestra Pedido #N cancelado', async ({
  page,
  browser,
}) => {
  const slug = await prepararRestauranteYCocina(page, 'e2e-canc-cli');
  const cocina = page;
  await esperarTableroConectado(cocina);

  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await enviarPedidoDeAgua(cliente, slug);
    await expect(cocina.getByRole('article', { name: 'Pedido #1', exact: true })).toHaveCount(0);

    // Sin escribir el código, el cliente cancela desde la página de confirmación.
    await cliente.getByRole('button', { name: 'Cancelar pedido' }).click();
    await expect(cliente.getByText('¿Seguro que quieres cancelar el pedido #1?')).toBeVisible();
    await cliente.getByRole('button', { name: 'Sí, cancelar' }).click();
    await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 cancelado' })).toBeVisible();
    await expect(cliente.getByRole('button', { name: 'Confirmar pedido' })).toHaveCount(0);

    // La Cocina, abierta todo el tiempo, nunca lo muestra: ni ahora ni tras recargar (el servidor no lo lista).
    await expect(cocina.getByRole('article')).toHaveCount(0);
    await expect(cocina.getByText('No hay pedidos por preparar')).toBeVisible();
    await cocina.reload();
    await expect(cocina.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();
    await expect(cocina.getByText('No hay pedidos por preparar')).toBeVisible();
    await expect(cocina.getByRole('article')).toHaveCount(0);
  } finally {
    await contexto.close();
  }
});
