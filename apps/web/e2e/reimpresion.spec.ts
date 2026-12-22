import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { pedidoCaja, simularTableroCaja, type OpcionesTablero, type PedidoTableroSimulado } from './apiSimuladaTablero';
import { simularHub } from './hubSimulado';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

// Feature 030 (PRN-04): reimprimir tickets desde el tablero.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = { slug: 'centro', nombre: 'Centro' };
const ZONA = 'America/Mexico_City';

function haceMinutos(minutos: number) {
  return new Date(Date.now() - minutos * 60_000 - 20_000).toISOString();
}

function pedido(page: Page, numero: number) {
  return page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
}

async function entrar(page: Page, rol: string) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol, sucursales: [CENTRO] });
  await simularSucursales(page, 'la-esquina', [sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' })]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

async function abrirCaja(page: Page, pedidos: PedidoTableroSimulado[], extra: Omit<OpcionesTablero, 'pedidos'> = {}) {
  const api = await simularTableroCaja(page, 'la-esquina', 'centro', { pedidos, zonaHoraria: ZONA, ...extra });
  await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, 'cajero');
  await page.goto('/r/la-esquina/tablero/caja');
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  return api;
}

const reimpresiones = (peticiones: { metodo: string; ruta: string; cuerpo?: unknown }[]) =>
  peticiones.filter((p) => p.metodo === 'POST' && p.ruta.endsWith('/reimpresion'));

test('030/RF-11: Caja abre ¿Qué ticket reimprimir?, elige Cocina, envía { estacion: \'Cocina\' } y ve Reimpresión enviada a Cocina', async ({ page }) => {
  const api = await abrirCaja(page, [
    pedidoCaja({ id: 'p41', numero: 41, estado: 'EnPreparacion', creadoEn: haceMinutos(6) }),
  ]);

  await pedido(page, 41).getByRole('button', { name: 'Reimprimir', exact: true }).click();
  const dialogo = page.getByRole('dialog');
  await expect(dialogo.getByRole('heading', { name: '¿Qué ticket reimprimir?' })).toBeVisible();
  await expect(dialogo.getByRole('button', { name: 'Mostrador', exact: true })).toBeVisible();
  await dialogo.getByRole('button', { name: 'Cocina', exact: true }).click();

  await expect(pedido(page, 41).getByRole('status')).toHaveText('Reimpresión enviada a Cocina');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  expect(reimpresiones(api.peticiones)).toEqual([
    { metodo: 'POST', ruta: 'p41/reimpresion', cuerpo: { estacion: 'Cocina' } },
  ]);
});

test('030/RF-11: Cancelar cierra la pregunta sin enviar nada', async ({ page }) => {
  const api = await abrirCaja(page, [pedidoCaja({ id: 'p41', numero: 41, creadoEn: haceMinutos(5) })]);

  await pedido(page, 41).getByRole('button', { name: 'Reimprimir', exact: true }).click();
  const dialogo = page.getByRole('dialog');
  await expect(dialogo).toBeVisible();
  await dialogo.getByRole('button', { name: 'Cancelar', exact: true }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  expect(reimpresiones(api.peticiones)).toEqual([]);
});

test('030/RF-13: con un 409 en cola, Caja ve «Ya hay un ticket de Cocina esperando impresión» en ese pedido', async ({ page }) => {
  await abrirCaja(
    page,
    [
      pedidoCaja({ id: 'p41', numero: 41, creadoEn: haceMinutos(6) }),
      pedidoCaja({ id: 'p42', numero: 42, creadoEn: haceMinutos(4) }),
    ],
    { acciones: [{ status: 409, title: 'Conflicto', detail: 'Ya hay un ticket de Cocina esperando impresión' }] },
  );

  await pedido(page, 41).getByRole('button', { name: 'Reimprimir', exact: true }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Cocina', exact: true }).click();

  await expect(pedido(page, 41).getByRole('alert')).toHaveText('Ya hay un ticket de Cocina esperando impresión');
  await expect(pedido(page, 42).getByRole('alert')).toHaveCount(0);
});

test('030/RF-17: Cocina reimprime con un toque y ve Reimpresión enviada a Cocina', async ({ page }) => {
  const api = await simularTableroCaja(page, 'la-esquina', 'centro', {
    pedidos: [pedidoCaja({ id: 'p41', numero: 41, estado: 'EnPreparacion', creadoEn: haceMinutos(6) })],
    zonaHoraria: ZONA,
  });
  await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, 'cocinero');
  await page.goto('/r/la-esquina/tablero/cocina');
  await expect(page.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();

  await pedido(page, 41).getByRole('button', { name: 'Reimprimir', exact: true }).click();

  await expect(pedido(page, 41).getByRole('status')).toHaveText('Reimpresión enviada a Cocina');
  await expect(page.getByText('¿Qué ticket reimprimir?')).toHaveCount(0);
  expect(reimpresiones(api.peticiones)).toEqual([
    { metodo: 'POST', ruta: 'p41/reimpresion', cuerpo: { estacion: 'Cocina' } },
  ]);
});
