import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad } from './apiSimulada';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import {
  grupoPublico,
  platilloConfigurable,
  platilloSimple,
  simularMenu,
  type MenuPublicoSimulado,
} from './apiSimuladaMenu';

// Feature 013: variantes y modificadores en la web (panel "Elegir", pedido por líneas, "Tu pedido" editable).

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

const CENTRO = sucursalDirectorio({ nombre: 'Centro', slug: 'centro' });
const NORTE = sucursalDirectorio({
  nombre: 'Norte',
  slug: 'norte',
  abierta: false,
  estado: 'Cerrado · abre mañana a las 09:00',
});

const SALSA = grupoPublico({
  id: 'g-salsa',
  nombre: 'Salsa',
  minimo: 1,
  maximo: 1,
  opciones: [
    { id: 'o-verde', nombre: 'Verde', precioExtra: 0 },
    { id: 'o-roja', nombre: 'Roja', precioExtra: 0 },
  ],
});

const EXTRAS = grupoPublico({
  id: 'g-extras',
  nombre: 'Extras',
  minimo: 0,
  maximo: 2,
  opciones: [
    { id: 'o-queso', nombre: 'Queso', precioExtra: 10 },
    { id: 'o-aguacate', nombre: 'Aguacate', precioExtra: 15 },
    { id: 'o-crema', nombre: 'Crema', precioExtra: 5 },
  ],
});

const POZOLE = platilloConfigurable({
  id: 'p-pozole',
  nombre: 'Pozole',
  precioDesde: 95,
  descripcion: 'Con tostadas',
  ingredientes: ['Maíz', 'Cerdo'],
  grupos: [SALSA],
  variantes: [
    { id: 'v-chico', nombre: 'Chico', precio: 95, grupos: [] },
    { id: 'v-grande', nombre: 'Grande', precio: 120, grupos: [EXTRAS] },
  ],
});

const AGUA = platilloSimple({ id: 'p-agua', nombre: 'Agua de jamaica', precio: 33.33 });

export const MENU_ELECCION: MenuPublicoSimulado = {
  categorias: [
    { id: 'c1', nombre: 'Pozoles', platillos: [POZOLE] },
    { id: 'c2', nombre: 'Bebidas', platillos: [AGUA] },
  ],
};

async function abrir(page: Page, sucursal = 'centro', menu: MenuPublicoSimulado = MENU_ELECCION) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  const api = await simularMenu(page, 'la-esquina', sucursal, menu);
  await page.goto(`/r/la-esquina/s/${sucursal}`);
  return api;
}

/** Deja un pedido guardado (formato v2) antes de la primera carga, sólo una vez. */
async function precargar(page: Page, sucursal: string, valor: unknown) {
  await page.addInitScript(
    ({ clave, texto }) => {
      if (!sessionStorage.getItem('__precargado')) {
        sessionStorage.setItem(clave, texto);
        sessionStorage.setItem('__precargado', '1');
      }
    },
    { clave: `carrito:la-esquina:${sucursal}`, texto: JSON.stringify(valor) },
  );
}

function tarjeta(page: Page, nombre: string) {
  return page.getByRole('article', { name: nombre });
}

function panel(page: Page) {
  return page.getByRole('dialog', { name: 'Pozole' });
}

function grupo(page: Page, nombre: string) {
  return panel(page).getByRole('group', { name: new RegExp(nombre) });
}

async function elegir(page: Page) {
  await tarjeta(page, 'Pozole').getByRole('button', { name: 'Elegir Pozole' }).click();
  await expect(panel(page)).toBeVisible();
}

/** Configura Grande + Roja + Queso con la cantidad dada y la agrega. */
async function agregarGrandeRojaQueso(page: Page, cantidad: number) {
  await elegir(page);
  await panel(page).getByRole('radio', { name: /Grande/ }).check();
  await grupo(page, 'Salsa').getByRole('radio', { name: /Roja/ }).check();
  await grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ }).check();
  for (let i = 1; i < cantidad; i++) await panel(page).getByRole('button', { name: 'Agregar uno', exact: true }).click();
  await panel(page).getByRole('button', { name: 'Agregar al pedido' }).click();
  await expect(panel(page)).toHaveCount(0);
}

test('013/RF-04: un configurable muestra Elegir y cuántos hay en el pedido', async ({ page }) => {
  await abrir(page);

  await expect(tarjeta(page, 'Pozole')).toContainText('Desde $95.00');
  await expect(tarjeta(page, 'Pozole').getByRole('button', { name: 'Elegir Pozole' })).toBeVisible();
  await expect(tarjeta(page, 'Pozole')).not.toContainText('en tu pedido');

  await agregarGrandeRojaQueso(page, 2);
  await expect(tarjeta(page, 'Pozole')).toContainText('2 en tu pedido');
});

test('013/RF-05: el panel muestra descripción, ingredientes, variantes y se cierra con Escape', async ({ page }) => {
  await abrir(page);
  await elegir(page);

  await expect(panel(page)).toContainText('Con tostadas');
  await expect(panel(page)).toContainText('Incluye: Maíz, Cerdo');
  await expect(panel(page).getByRole('radio', { name: /Chico/ })).toBeChecked();
  await expect(panel(page).getByRole('radio', { name: /Chico/ })).toHaveAccessibleName(/\$95\.00/);
  await expect(panel(page).getByRole('radio', { name: /Grande/ })).toHaveAccessibleName(/\$120\.00/);

  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(tarjeta(page, 'Pozole').getByRole('button', { name: 'Elegir Pozole' })).toBeFocused();
  await expect(page.getByText('0 artículos')).toBeVisible();

  await elegir(page);
  await panel(page).getByRole('button', { name: 'Cerrar' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
});

test('013/RF-06: grupos con Obligatorio u Opcional, regla y costo extra; al máximo se deshabilitan las casillas', async ({ page }) => {
  await abrir(page);
  await elegir(page);

  await expect(grupo(page, 'Salsa')).toContainText('Obligatorio');
  await expect(grupo(page, 'Salsa')).toContainText('Elige 1');
  await expect(grupo(page, 'Salsa').getByRole('radio')).toHaveCount(2);
  await expect(grupo(page, 'Salsa')).not.toContainText('+$');

  await panel(page).getByRole('radio', { name: /Grande/ }).check();
  await expect(grupo(page, 'Extras')).toContainText('Opcional');
  await expect(grupo(page, 'Extras')).toContainText('Hasta 2');
  await expect(grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ })).toHaveAccessibleName(/\+\$10\.00/);

  await grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ }).check();
  await grupo(page, 'Extras').getByRole('checkbox', { name: /Aguacate/ }).check();
  await expect(grupo(page, 'Extras').getByRole('checkbox', { name: /Crema/ })).toBeDisabled();

  await grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ }).uncheck();
  await expect(grupo(page, 'Extras').getByRole('checkbox', { name: /Crema/ })).toBeEnabled();
});

test('013/RF-07: el grupo de la variante Grande aparece y se limpia al volver a Chico', async ({ page }) => {
  await abrir(page);
  await elegir(page);
  await expect(grupo(page, 'Extras')).toHaveCount(0);

  await panel(page).getByRole('radio', { name: /Grande/ }).check();
  await grupo(page, 'Salsa').getByRole('radio', { name: /Roja/ }).check();
  await grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ }).check();
  await expect(panel(page)).toContainText('$130.00');

  await panel(page).getByRole('radio', { name: /Chico/ }).check();
  await expect(grupo(page, 'Extras')).toHaveCount(0);
  await expect(grupo(page, 'Salsa').getByRole('radio', { name: /Roja/ })).toBeChecked();
  await expect(panel(page)).toContainText('$95.00');

  await panel(page).getByRole('radio', { name: /Grande/ }).check();
  await expect(grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ })).not.toBeChecked();
});

test('013/RF-08: el precio cambia con extras y cantidad', async ({ page }) => {
  await abrir(page);
  await elegir(page);
  await panel(page).getByRole('radio', { name: /Grande/ }).check();
  await grupo(page, 'Salsa').getByRole('radio', { name: /Roja/ }).check();
  await grupo(page, 'Extras').getByRole('checkbox', { name: /Queso/ }).check();
  await expect(panel(page)).toContainText('$130.00');
  await expect(panel(page).getByRole('button', { name: 'Quitar uno', exact: true })).toBeDisabled();

  await panel(page).getByRole('button', { name: 'Agregar uno', exact: true }).click();
  await expect(panel(page)).toContainText('$260.00');
});

test('013/RF-09: Agregar al pedido se habilita al cumplir el obligatorio', async ({ page }) => {
  await abrir(page);
  await elegir(page);

  await expect(panel(page).getByRole('button', { name: 'Agregar al pedido' })).toBeDisabled();
  await expect(grupo(page, 'Salsa')).toContainText('Elige 1 más');

  await grupo(page, 'Salsa').getByRole('radio', { name: /Verde/ }).check();
  await expect(grupo(page, 'Salsa')).not.toContainText('Elige 1 más');
  await expect(panel(page).getByRole('button', { name: 'Agregar al pedido' })).toBeEnabled();
});

test('013/RF-10: la misma configuración suma y otra crea otra línea; tope 99', async ({ page }) => {
  await abrir(page);

  await agregarGrandeRojaQueso(page, 2);
  await expect(page.getByText('2 artículos')).toBeVisible();
  await expect(page.getByText('$260.00')).toBeVisible();

  await agregarGrandeRojaQueso(page, 1);
  await expect(page.getByText('3 artículos')).toBeVisible();
  await expect(page.getByText('$390.00')).toBeVisible();

  await elegir(page);
  await grupo(page, 'Salsa').getByRole('radio', { name: /Verde/ }).check();
  await panel(page).getByRole('button', { name: 'Agregar al pedido' }).click();
  await expect(page.getByText('4 artículos')).toBeVisible();
  await expect(page.getByText('$485.00')).toBeVisible();
  await expect(tarjeta(page, 'Pozole')).toContainText('4 en tu pedido');
});

test('013/RF-10: sumar más de 99 de la misma configuración se queda en 99 con aviso', async ({ page }) => {
  await precargar(page, 'centro', { v: 2, lineas: [{ varianteId: 'v-chico', opcionIds: ['o-verde'], cantidad: 98 }] });
  await abrir(page);
  await expect(page.getByText('98 artículos')).toBeVisible();

  await elegir(page);
  await grupo(page, 'Salsa').getByRole('radio', { name: /Verde/ }).check();
  await panel(page).getByRole('button', { name: 'Agregar uno', exact: true }).click();
  await panel(page).getByRole('button', { name: 'Agregar al pedido' }).click();

  await expect(page.getByText('Llegaste al máximo de 99 de este platillo.')).toBeVisible();
  await expect(page.getByText('99 artículos')).toBeVisible();
});

test('013/RF-16: con la sucursal cerrada el panel no deja agregar', async ({ page }) => {
  await abrir(page, 'norte');
  await elegir(page);

  await expect(panel(page)).toContainText('Cerrado · abre mañana a las 09:00');
  await grupo(page, 'Salsa').getByRole('radio', { name: /Verde/ }).check();
  await expect(panel(page).getByRole('button', { name: 'Agregar al pedido' })).toBeDisabled();
});

// T-06: líneas guardadas en el menú.

const AVISO_QUITADOS = 'Algunos platillos ya no están disponibles y se quitaron de tu pedido.';

test('013/RF-11: al recargar se conservan las líneas y el formato de la 012 se convierte', async ({ page }) => {
  await precargar(page, 'centro', { 'v-p-agua': 2 });
  await abrir(page);
  await expect(page.getByText('2 artículos')).toBeVisible();
  await expect(page.getByText(AVISO_QUITADOS)).toHaveCount(0);

  await agregarGrandeRojaQueso(page, 1);
  await expect(page.getByText('3 artículos')).toBeVisible();

  await page.reload();
  await expect(page.getByText('3 artículos')).toBeVisible();
  await expect(tarjeta(page, 'Pozole')).toContainText('1 en tu pedido');
  await expect(tarjeta(page, 'Agua de jamaica').getByText('2', { exact: true })).toBeVisible();
  const guardado = await page.evaluate(() => JSON.parse(sessionStorage.getItem('carrito:la-esquina:centro') ?? 'null'));
  expect(guardado.v).toBe(2);
  expect(guardado.lineas).toHaveLength(2);
});

test('013/RF-12: la barra suma líneas con extras', async ({ page }) => {
  await precargar(page, 'centro', {
    v: 2,
    lineas: [
      { varianteId: 'v-grande', opcionIds: ['o-aguacate', 'o-queso', 'o-roja'], cantidad: 2 },
      { varianteId: 'v-chico', opcionIds: ['o-verde'], cantidad: 1 },
      { varianteId: 'v-p-agua', opcionIds: [], cantidad: 3 },
    ],
  });
  await abrir(page);

  // (120 + 10 + 15) × 2 + 95 + 33.33 × 3 = 290 + 95 + 99.99
  await expect(page.getByText('$484.99')).toBeVisible();
  await expect(page.getByText('6 artículos')).toBeVisible();
  await expect(tarjeta(page, 'Pozole')).toContainText('3 en tu pedido');
});

test('013/RF-13: una línea con una opción que ya no está se quita con el aviso', async ({ page }) => {
  // o-crema ya no está; v-mediano ya no se ofrece; la de Chico sin salsa no cumple el obligatorio.
  await precargar(page, 'centro', {
    v: 2,
    lineas: [
      { varianteId: 'v-grande', opcionIds: ['o-crema-vieja', 'o-roja'], cantidad: 1 },
      { varianteId: 'v-mediano', opcionIds: ['o-verde'], cantidad: 1 },
      { varianteId: 'v-chico', opcionIds: [], cantidad: 1 },
      { varianteId: 'v-chico', opcionIds: ['o-verde'], cantidad: 2 },
    ],
  });
  await abrir(page);

  await expect(page.getByText(AVISO_QUITADOS)).toBeVisible();
  await expect(page.getByText('2 artículos')).toBeVisible();
  await expect(page.getByText('$190.00')).toBeVisible();

  await page.reload();
  await expect(page.getByText(AVISO_QUITADOS)).toHaveCount(0);
  await expect(page.getByText('2 artículos')).toBeVisible();
});

// T-07: "Tu pedido" editable.

async function abrirPedido(page: Page, sucursal: string, lineas: unknown[]) {
  await precargar(page, sucursal, { v: 2, lineas });
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO, NORTE]);
  await simularMenu(page, 'la-esquina', sucursal, MENU_ELECCION);
  await page.goto(`/r/la-esquina/s/${sucursal}/pedido`);
  await expect(page.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
}

function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ hasText: nombre });
}

const POZOLE_GRANDE = { varianteId: 'v-grande', opcionIds: ['o-queso', 'o-roja'], cantidad: 2 };
const AGUA_1 = { varianteId: 'v-p-agua', opcionIds: [], cantidad: 1 };

test('013/RF-14: cada línea muestra su configuración, cantidad, precio y subtotal', async ({ page }) => {
  await abrirPedido(page, 'centro', [POZOLE_GRANDE, AGUA_1]);

  await expect(fila(page, 'Pozole')).toContainText('Grande · Salsa: Roja · Extras: Queso');
  await expect(fila(page, 'Pozole')).toContainText('$130.00');
  await expect(fila(page, 'Pozole')).toContainText('$260.00');
  await expect(fila(page, 'Agua de jamaica')).toContainText('$33.33');
  await expect(fila(page, 'Agua de jamaica')).not.toContainText('·');
  await expect(page.getByText('$293.33')).toBeVisible();
});

test('013/RF-15: más, menos y quitar recalculan hasta Tu pedido está vacío', async ({ page }) => {
  await abrirPedido(page, 'centro', [POZOLE_GRANDE, AGUA_1]);

  await page.getByRole('button', { name: 'Agregar uno de Pozole' }).click();
  await expect(fila(page, 'Pozole')).toContainText('$390.00');
  await expect(page.getByText('$423.33')).toBeVisible();

  await page.getByRole('button', { name: 'Quitar uno de Pozole' }).click();
  await page.getByRole('button', { name: 'Quitar uno de Pozole' }).click();
  await expect(fila(page, 'Pozole')).toContainText('$130.00');
  await expect(page.getByRole('button', { name: 'Quitar uno de Pozole' })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Quitar uno de Agua de jamaica' })).toBeDisabled();

  await page.getByRole('button', { name: 'Quitar Pozole del pedido' }).click();
  await expect(fila(page, 'Pozole')).toHaveCount(0);

  await page.getByRole('button', { name: 'Quitar Agua de jamaica del pedido' }).click();
  await expect(page.getByText('Tu pedido está vacío')).toBeVisible();

  await page.getByRole('link', { name: 'Ver el menú' }).click();
  await expect(page.getByText('0 artículos')).toBeVisible();
});

test('013/RF-13: Tu pedido avisa de las líneas quitadas', async ({ page }) => {
  await abrirPedido(page, 'centro', [{ varianteId: 'v-mediano', opcionIds: ['o-verde'], cantidad: 1 }, AGUA_1]);

  await expect(page.getByText(AVISO_QUITADOS)).toBeVisible();
  await expect(fila(page, 'Agua de jamaica')).toBeVisible();
  await expect(fila(page, 'Pozole')).toHaveCount(0);
});

test('013/RF-16: con la sucursal cerrada los botones de cantidad están deshabilitados', async ({ page }) => {
  await abrirPedido(page, 'norte', [POZOLE_GRANDE]);

  await expect(page.getByRole('button', { name: 'Agregar uno de Pozole' })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Quitar uno de Pozole' })).toBeDisabled();
  await expect(page.getByText('Cerrado · abre mañana a las 09:00')).toBeVisible();
});
