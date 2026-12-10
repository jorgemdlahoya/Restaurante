import { test, expect } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 017 contra el sistema levantado: el administrador general tiene abiertas Cocina y Caja
// (dos páginas, sin recargar); el cliente confirma su pedido y éste aparece en Cocina en menos de 2 s (RNF-01), pasa
// por preparación y lista (Caja lo refleja sin recargar, RF-21), se cobra y se entrega. Necesita la API con
// WHATSAPP_MODO_PRUEBAS=true (el código de confirmación se muestra en la página).

test('017/RF-18: un pedido confirmado aparece en Cocina abierta sin recargar en menos de 2 s, pasa por preparación y lista, y en Caja se cobra y se entrega', async ({
  page,
  browser,
}) => {
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-tab');

  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Bebidas', '1');
  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Agua de jamaica', '33.33');

  // Cocina y Caja abiertas con la sesión del administrador general (una sola sucursal: entra directo).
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
  // El aviso se muestra mientras no hay conexión, también al inicio: antes de comprobar que desapareció,
  // la página debe estar montada del todo (si no, la ausencia sería trivial).
  for (const tablero of [cocina, caja]) {
    await expect(tablero.getByRole('button', { name: 'Activar sonido' })).toBeVisible();
    await expect(tablero.getByText('Sin conexión en tiempo real. Reconectando…')).toHaveCount(0);
  }

  // El cliente (contexto nuevo, sin sesión) pide un agua, envía el pedido y todavía no lo confirma.
  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    await enviarPedido(cliente, 'José Ñúñez', '55 1234 5678');
    await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();

    // Sin confirmar, el pedido no está en el tablero.
    await expect(cocina.getByRole('article', { name: 'Pedido #1', exact: true })).toHaveCount(0);

    // RNF-01: el pedido aparece en la Cocina ya abierta, sin recargar, en menos de 2 s tras confirmar.
    const inicio = await confirmarPedidoConCodigo(cliente, 1);
    const tarjetaCocina = cocina.getByRole('article', { name: 'Pedido #1', exact: true });
    await expect(tarjetaCocina).toBeVisible({ timeout: 10_000 });
    const transcurrido = Date.now() - inicio;
    console.log(`RNF-01: el pedido apareció en Cocina ${transcurrido} ms después de confirmar`);
    expect(transcurrido).toBeLessThan(2000);
    await expect(tarjetaCocina).toContainText('Agua de jamaica');

    // En Caja también aparece, por cobrar.
    const tarjetaCaja = caja.getByRole('article', { name: 'Pedido #1', exact: true });
    await expect(tarjetaCaja).toBeVisible();
    await expect(tarjetaCaja).toContainText('Nuevo');
    await expect(tarjetaCaja).toContainText('Por cobrar');
    await expect(tarjetaCaja.getByRole('button', { name: 'Entregada' })).toHaveCount(0);

    // Cocina: iniciar preparación y marcar lista; Caja lo refleja sin recargar (RF-21).
    await tarjetaCocina.getByRole('button', { name: 'Iniciar preparación' }).click();
    await expect(tarjetaCaja).toContainText('En preparación');
    await tarjetaCocina.getByRole('button', { name: 'Lista' }).click();
    await expect(tarjetaCaja).toContainText('Lista para entregar');
    await expect(cocina.getByText('No hay pedidos por preparar')).toBeVisible();
    await expect(tarjetaCaja.getByRole('button', { name: 'Entregada' })).toBeDisabled();
    await expect(tarjetaCaja).toContainText('Cobra antes de entregar');

    // Caja: cobrar (con confirmación) y entregar.
    await tarjetaCaja.getByRole('button', { name: 'Pagado' }).click();
    await caja.getByRole('button', { name: 'Sí, cobrado' }).click();
    await expect(tarjetaCaja).toContainText('Pagado');
    await expect(tarjetaCaja).not.toContainText('Por cobrar');
    await tarjetaCaja.getByRole('button', { name: 'Entregada' }).click();
    await expect(caja.getByRole('article', { name: 'Pedido #1', exact: true })).toHaveCount(0);
    await expect(caja.getByText('No hay pedidos activos')).toBeVisible();
  } finally {
    await contexto.close();
  }
});
