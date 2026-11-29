import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { categoria, simularCategorias } from './apiSimuladaCategorias';
import { platillo, simularPlatillos } from './apiSimuladaPlatillos';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';
import { simularVariantes, variante, type VarianteSimulada } from './apiSimuladaVariantes';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' });

const BEBIDAS = categoria({ id: 'c1', nombre: 'Bebidas', orden: 1 });
const HORCHATA = platillo({ id: 'p1', categoriaId: 'c1', nombre: 'Agua de horchata', orden: 1 });

// Desordenadas a propósito: la pantalla debe mostrarlas por precio.
const LITRO = variante({ id: 'v1', platilloId: 'p1', nombre: '1 litro', precio: 45.5, sku: 'AGU-1L' });
const MEDIO = variante({ id: 'v2', platilloId: 'p1', nombre: '1/2 litro', precio: 25 });

async function entrar(page: Page, rol = 'administrador_general') {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', {
    nombreUsuario: 'ana',
    rol,
    sucursales: [{ slug: 'centro', nombre: 'Centro' }],
  });
  await simularSucursales(page, 'la-esquina', [CENTRO]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

/** Simula categorías, platillos y variantes; devuelve los registros de todos. */
async function simularMenu(page: Page, variantes: VarianteSimulada[] = [LITRO, MEDIO], eliminarUnica = false) {
  const apiCategorias = await simularCategorias(page, 'la-esquina', [BEBIDAS]);
  const apiPlatillos = await simularPlatillos(page, 'la-esquina', apiCategorias.categorias, [HORCHATA]);
  const apiVariantes = await simularVariantes(page, 'la-esquina', apiPlatillos.platillos, variantes, { eliminarUnica });
  return { apiCategorias, apiPlatillos, apiVariantes };
}

function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

function filasDeDatos(page: Page) {
  return page.getByRole('row').filter({ has: page.getByRole('cell') });
}

test('007/RF-16: desde platillos se abre la lista de variantes ordenada por precio', async ({ page }) => {
  await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/categorias/c1/platillos');

  await fila(page, 'Agua de horchata').getByRole('link', { name: 'Variantes' }).click();

  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/platillos\/p1\/variantes$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Variantes de Agua de horchata' })).toBeVisible();
  for (const columna of ['Nombre', 'Precio', 'SKU', 'Estado']) {
    await expect(page.getByRole('columnheader', { name: columna, exact: true })).toBeVisible();
  }
  await expect(page.getByRole('button', { name: 'Nueva variante' })).toBeVisible();
  await expect(filasDeDatos(page)).toHaveCount(2);
  await expect(filasDeDatos(page).nth(0)).toContainText('1/2 litro');
  await expect(filasDeDatos(page).nth(0)).toContainText('$25.00');
  await expect(filasDeDatos(page).nth(1)).toContainText('1 litro');
  await expect(filasDeDatos(page).nth(1)).toContainText('$45.50');
  await expect(fila(page, '1 litro')).toContainText('AGU-1L');
  await expect(fila(page, '1 litro')).toContainText('Activa');

  await page.getByRole('link', { name: 'Platillos de Bebidas' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/categorias\/c1\/platillos$/);
});

test('007/RF-16: sin variantes activas se muestra el aviso', async ({ page }) => {
  await simularMenu(page, [variante({ id: 'v9', platilloId: 'p1', nombre: 'Regular', precio: 0, activa: false })]);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await expect(page.getByText('Este platillo no tiene variantes activas: no se muestra a los clientes.')).toBeVisible();
  await expect(fila(page, 'Regular')).toContainText('Inactiva');
});

test('007/RF-16: el alta crea la variante con precio y SKU', async ({ page }) => {
  const { apiVariantes } = await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await page.getByRole('button', { name: 'Nueva variante' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva variante' });
  await formulario.getByLabel('Nombre', { exact: true }).fill('Jarra');
  await expect(formulario).toContainText('5/24');
  await formulario.getByLabel('Precio').fill('90');
  await formulario.getByLabel('SKU (opcional)').fill('AGU-JARRA');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.getByRole('form', { name: 'Nueva variante' })).toHaveCount(0);
  await expect(fila(page, 'Jarra')).toContainText('$90.00');
  await expect(filasDeDatos(page).nth(2)).toContainText('Jarra');
  expect(apiVariantes.altas).toEqual([{ platilloId: 'p1', cuerpo: { nombre: 'Jarra', precio: 90, sku: 'AGU-JARRA' } }]);
});

test('007/RF-16: editar cambia el precio', async ({ page }) => {
  const { apiVariantes } = await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await fila(page, '1 litro').getByRole('button', { name: 'Editar' }).click();
  const formulario = page.getByRole('form', { name: 'Editar 1 litro' });
  await expect(formulario.getByLabel('Precio')).toHaveValue('45.5');
  await formulario.getByLabel('Precio').fill('48');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(formulario).toHaveCount(0);
  await expect(fila(page, '1 litro')).toContainText('$48.00');
  expect(apiVariantes.ediciones).toEqual([{ id: 'v1', cuerpo: { nombre: '1 litro', precio: 48, sku: 'AGU-1L' } }]);
});

test('007/RF-15: el alta de platillo pide el precio', async ({ page }) => {
  const { apiPlatillos } = await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/categorias/c1/platillos');

  await page.getByRole('button', { name: 'Nuevo platillo' }).click();
  const formulario = page.getByRole('form', { name: 'Nuevo platillo' });
  await formulario.getByLabel('Nombre', { exact: true }).fill('Agua de jamaica');
  await formulario.getByLabel('Orden').fill('2');
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(formulario.getByLabel('Precio')).toHaveAttribute('aria-invalid', 'true');
  expect(apiPlatillos.altas).toEqual([]);

  await formulario.getByLabel('Precio').fill('85');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.getByRole('form', { name: 'Nuevo platillo' })).toHaveCount(0);
  expect(apiPlatillos.altas).toEqual([
    { categoriaId: 'c1', cuerpo: expect.objectContaining({ nombre: 'Agua de jamaica', precio: 85 }) },
  ]);
});

test('007/RF-19: otro rol vuelve al inicio', async ({ page }) => {
  await simularMenu(page);
  await entrar(page, 'cajero');
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
});

test('007/RF-19: un platillo que no existe muestra Platillo no encontrado', async ({ page }) => {
  await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/no-existe/variantes');

  await expect(page.getByText('Platillo no encontrado')).toBeVisible();
  await page.getByRole('link', { name: 'Categorías' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/categorias$/);
});

test('007/RF-18: eliminar una variante pide confirmación y quita la fila', async ({ page }) => {
  const { apiVariantes } = await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await fila(page, '1 litro').getByRole('button', { name: 'Eliminar' }).click();
  const dialogo = page.getByRole('dialog', { name: '¿Eliminar 1 litro?' });
  await expect(dialogo).toContainText('No se podrá recuperar. Si sólo quieres ocultarla, desactívala.');
  await dialogo.getByRole('button', { name: 'Cancelar' }).click();
  await expect(dialogo).toHaveCount(0);
  expect(apiVariantes.eliminaciones).toEqual([]);

  await fila(page, '1 litro').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar 1 litro?' }).getByRole('button', { name: 'Eliminar' }).click();

  await expect(fila(page, '1 litro')).toHaveCount(0);
  await expect(fila(page, '1/2 litro')).toBeVisible();
  expect(apiVariantes.eliminaciones).toEqual(['v1']);
});

test('007/RF-18: desactivar y activar no piden confirmación', async ({ page }) => {
  const { apiVariantes } = await simularMenu(page);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await fila(page, '1 litro').getByRole('button', { name: 'Desactivar' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(fila(page, '1 litro')).toContainText('Inactiva');

  await fila(page, '1 litro').getByRole('button', { name: 'Activar' }).click();
  await expect(fila(page, '1 litro')).not.toContainText('Inactiva');
  await expect(fila(page, '1 litro')).toContainText('Activa');
  expect(apiVariantes.cambiosDeEstado).toEqual([
    { id: 'v1', cuerpo: { activa: false } },
    { id: 'v1', cuerpo: { activa: true } },
  ]);
});

test('007/RF-08: desactivar la única variante activa muestra el aviso', async ({ page }) => {
  await simularMenu(page, [LITRO]);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  const aviso = page.getByText('Este platillo no tiene variantes activas: no se muestra a los clientes.');
  await expect(aviso).toHaveCount(0);
  await fila(page, '1 litro').getByRole('button', { name: 'Desactivar' }).click();

  await expect(fila(page, '1 litro')).toContainText('Inactiva');
  await expect(aviso).toBeVisible();
});

test('007/RF-10: eliminar la única variante muestra que no se puede', async ({ page }) => {
  const { apiVariantes } = await simularMenu(page, [LITRO], true);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/platillos/p1/variantes');

  await fila(page, '1 litro').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar 1 litro?' }).getByRole('button', { name: 'Eliminar' }).click();

  await expect(page.getByRole('alert')).toContainText('No se puede eliminar la única variante del platillo');
  await expect(fila(page, '1 litro')).toBeVisible();
  expect(apiVariantes.eliminaciones).toEqual(['v1']);
});
