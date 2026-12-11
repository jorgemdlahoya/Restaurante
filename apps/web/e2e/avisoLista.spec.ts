import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { pedidoCaja, simularTableroCaja, type PedidoTableroSimulado } from './apiSimuladaTablero';
import { simularHub } from './hubSimulado';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

// Feature 020 (WEB-04): etiqueta de vocear al cliente en la tarjeta de Caja cuando el aviso de orden lista falló.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = { slug: 'centro', nombre: 'Centro' };
const ETIQUETA = '⚠ No se pudo avisar por WhatsApp — vocear al cliente';

function pedido(page: Page, numero: number) {
  return page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
}

async function abrirCaja(page: Page, pedidos: PedidoTableroSimulado[]) {
  const api = await simularTableroCaja(page, 'la-esquina', 'centro', { pedidos, zonaHoraria: 'America/Mexico_City' });
  const hub = await simularHub(page, 'la-esquina', 'centro');
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol: 'cajero' });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol: 'cajero', sucursales: [CENTRO] });
  await simularSucursales(page, 'la-esquina', [sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' })]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
  await page.goto('/r/la-esquina/tablero/caja');
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  return { api, hub };
}

test('020/RF-07: un pedido lista con avisoListaFallido muestra la etiqueta de vocear', async ({ page }) => {
  await abrirCaja(page, [pedidoCaja({ id: 'p7', numero: 7, estado: 'ListaParaEntrega', avisoListaFallido: true })]);

  const tarjeta = pedido(page, 7);
  await expect(tarjeta.getByRole('status').filter({ hasText: ETIQUETA })).toBeVisible();
  await expect(tarjeta).toContainText(ETIQUETA);
});

test('020/RF-07: sin avisoListaFallido no muestra la etiqueta', async ({ page }) => {
  await abrirCaja(page, [pedidoCaja({ id: 'p8', numero: 8, estado: 'ListaParaEntrega', avisoListaFallido: false })]);

  await expect(pedido(page, 8)).toBeVisible();
  await expect(page.getByText(ETIQUETA)).toHaveCount(0);
});

test('020/RF-07: la etiqueta no aparece en un pedido EnPreparacion aunque llegue marcado', async ({ page }) => {
  await abrirCaja(page, [pedidoCaja({ id: 'p9', numero: 9, estado: 'EnPreparacion', avisoListaFallido: true })]);

  await expect(pedido(page, 9)).toBeVisible();
  await expect(page.getByText(ETIQUETA)).toHaveCount(0);
});

test('020/RF-08: tras un aviso en tiempo real la etiqueta aparece sin recargar la página', async ({ page }) => {
  const { api, hub } = await abrirCaja(page, [pedidoCaja({ id: 'p10', numero: 10, estado: 'ListaParaEntrega' })]);
  await expect(pedido(page, 10)).toBeVisible();
  await expect(page.getByText(ETIQUETA)).toHaveCount(0);

  let recargas = 0;
  page.on('load', () => {
    recargas += 1;
  });
  api.actualizar('p10', { avisoListaFallido: true });
  await hub.emitir('p10', 'actualizado');

  await expect(pedido(page, 10)).toContainText(ETIQUETA);
  expect(recargas).toBe(0);
});
