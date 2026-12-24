import { expect, test, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { categoria, simularCategorias } from './apiSimuladaCategorias';
import {
  grupo,
  simularGrupos,
  simularGruposDePlatillo,
  type GruposDePlatilloSimulados,
  type GrupoSimulado,
} from './apiSimuladaModificadores';
import { platillo, simularPlatillos } from './apiSimuladaPlatillos';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' });

const PICOSO = grupo({ id: 'g1', nombre: 'Picoso', minimo: 0, maximo: 1, platillosQueLoUsan: 2 });
const GUISOS = grupo({ id: 'g2', nombre: 'Guisos', minimo: 2, maximo: 2 });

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

async function abrirCatalogo(page: Page, grupos: GrupoSimulado[] = [PICOSO, GUISOS]) {
  const api = await simularGrupos(page, 'la-esquina', grupos);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/modificadores');
  return api;
}

function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

function filasDeDatos(page: Page) {
  return page.getByRole('row').filter({ has: page.getByRole('cell') });
}

test('009/RF-19: el inicio enlaza a Modificadores y la tabla muestra regla, tipo y uso', async ({ page }) => {
  await simularGrupos(page, 'la-esquina', [PICOSO, GUISOS]);
  await entrar(page);

  await abrirSeccion(page, 'Modificadores');

  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/modificadores$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Grupos de modificadores' })).toBeVisible();
  for (const columna of ['Nombre', 'Regla', 'Tipo', 'Platillos', 'Estado']) {
    await expect(page.getByRole('columnheader', { name: columna, exact: true })).toBeVisible();
  }
  await expect(page.getByRole('button', { name: 'Nuevo grupo' })).toBeVisible();
  await expect(filasDeDatos(page)).toHaveCount(2);
  await expect(filasDeDatos(page).nth(0)).toContainText('Guisos');
  await expect(fila(page, 'Guisos')).toContainText('Elige 2');
  await expect(fila(page, 'Guisos')).toContainText('Obligatorio');
  await expect(fila(page, 'Picoso')).toContainText('Hasta 1');
  await expect(fila(page, 'Picoso')).toContainText('Opcional');
  await expect(fila(page, 'Picoso').getByRole('cell', { name: '2', exact: true })).toBeVisible();
  await expect(fila(page, 'Picoso')).toContainText('Activo');
});

test('009/RF-19: sin grupos se ve el aviso', async ({ page }) => {
  await abrirCatalogo(page, []);

  await expect(page.getByText('Todavía no hay grupos de modificadores.')).toBeVisible();
  await expect(filasDeDatos(page)).toHaveCount(0);
});

test('009/RF-20: el alta valida la regla en el navegador y crea el grupo', async ({ page }) => {
  const api = await abrirCatalogo(page);

  await page.getByRole('button', { name: 'Nuevo grupo' }).click();
  const formulario = page.getByRole('form', { name: 'Nuevo grupo' });
  await formulario.getByLabel('Nombre', { exact: true }).fill('Salsas');
  await expect(formulario).toContainText('6/24');
  await formulario.getByLabel('Mínimo').fill('3');
  await formulario.getByLabel('Máximo').fill('2');
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(formulario.getByText('El mínimo no puede ser mayor que el máximo')).toBeVisible();
  expect(api.altas).toEqual([]);

  await formulario.getByLabel('Mínimo').fill('0');
  await formulario.getByLabel('Máximo').fill('1');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.getByRole('form', { name: 'Nuevo grupo' })).toHaveCount(0);
  await expect(fila(page, 'Salsas')).toContainText('Hasta 1');
  expect(api.altas).toEqual([{ nombre: 'Salsas', minimo: 0, maximo: 1 }]);
});

test('009/RF-20: editar un grupo en uso avisa a cuántos platillos afecta', async ({ page }) => {
  const api = await abrirCatalogo(page);

  await fila(page, 'Picoso').getByRole('button', { name: 'Editar' }).click();
  const formulario = page.getByRole('form', { name: 'Editar Picoso' });
  await expect(formulario).toContainText('Este grupo lo usan 2 platillos: el cambio aplica a todos.');
  await expect(formulario.getByLabel('Máximo')).toHaveValue('1');
  await formulario.getByLabel('Máximo').fill('2');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(formulario).toHaveCount(0);
  await expect(fila(page, 'Picoso')).toContainText('Hasta 2');
  expect(api.ediciones).toEqual([{ id: 'g1', cuerpo: { nombre: 'Picoso', minimo: 0, maximo: 2 } }]);
});

test('009/RF-21: eliminar pide confirmación y un grupo en uso muestra el aviso', async ({ page }) => {
  const api = await abrirCatalogo(page);

  await fila(page, 'Guisos').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Guisos?' }).getByRole('button', { name: 'Cancelar' }).click();
  expect(api.eliminaciones).toEqual([]);
  await fila(page, 'Guisos').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Guisos?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(fila(page, 'Guisos')).toHaveCount(0);

  await fila(page, 'Picoso').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Picoso?' }).getByRole('button', { name: 'Eliminar' }).click();

  await expect(page.getByText('El grupo está en uso: desvincúlalo primero o desactívalo')).toBeVisible();
  await expect(fila(page, 'Picoso')).toBeVisible();
  expect(api.eliminaciones).toEqual(['g2', 'g1']);
});

test('009/RF-21: desactivar y activar no piden confirmación', async ({ page }) => {
  const api = await abrirCatalogo(page);

  await fila(page, 'Picoso').getByRole('button', { name: 'Desactivar' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(fila(page, 'Picoso')).toContainText('Inactivo');

  await fila(page, 'Picoso').getByRole('button', { name: 'Activar' }).click();
  await expect(fila(page, 'Picoso')).not.toContainText('Inactivo');
  expect(api.cambiosDeEstado).toEqual([
    { id: 'g1', cuerpo: { activo: false } },
    { id: 'g1', cuerpo: { activo: true } },
  ]);
});

test('009/RF-24: otro rol vuelve al inicio', async ({ page }) => {
  await simularGrupos(page, 'la-esquina', [PICOSO]);
  await entrar(page, 'cajero');
  await page.goto('/r/la-esquina/menu/modificadores');

  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
});

// --- Pantalla de modificadores de un platillo (T-08) ---

const POZOLES = categoria({ id: 'c1', nombre: 'Pozoles', orden: 1 });
const POZOLE = platillo({ id: 'p1', categoriaId: 'c1', nombre: 'Pozole', orden: 1 });
const SALSAS = grupo({ id: 'g3', nombre: 'Salsas', minimo: 1, maximo: 3 });

function estadoInicial(): GruposDePlatilloSimulados {
  return {
    platillo: [PICOSO],
    variantes: [
      { varianteId: 'v1', nombre: 'Grande', grupos: [] },
      { varianteId: 'v2', nombre: 'Chica', grupos: [GUISOS] },
    ],
  };
}

async function abrirPlatillo(page: Page, conflictoAlVincular?: string, ruta = '/r/la-esquina/menu/platillos/p1/modificadores') {
  const catalogo = [PICOSO, GUISOS, SALSAS];
  const apiCategorias = await simularCategorias(page, 'la-esquina', [POZOLES]);
  await simularPlatillos(page, 'la-esquina', apiCategorias.categorias, [POZOLE]);
  await simularGrupos(page, 'la-esquina', catalogo);
  const api = await simularGruposDePlatillo(page, 'la-esquina', 'p1', estadoInicial(), catalogo, { conflictoAlVincular });
  await entrar(page);
  await page.goto(ruta);
  return api;
}

function seccion(page: Page, nombre: string) {
  return page.getByRole('region', { name: nombre, exact: true });
}

function grupoEn(page: Page, seccionNombre: string, grupoNombre: string) {
  return seccion(page, seccionNombre).getByRole('listitem').filter({ hasText: grupoNombre });
}

async function agregar(page: Page, destino: string, grupoNombre: string) {
  await page.getByLabel('Aplicar a').selectOption({ label: destino });
  await page.getByLabel('Grupo', { exact: true }).selectOption({ label: grupoNombre });
  await page.getByRole('button', { name: 'Agregar grupo' }).click();
}

test('009/RF-22: desde platillos se abre la pantalla con las secciones del platillo y de cada variante', async ({ page }) => {
  await abrirPlatillo(page, undefined, '/r/la-esquina/menu/categorias/c1/platillos');

  await fila(page, 'Pozole').getByRole('link', { name: 'Modificadores' }).click();

  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/platillos\/p1\/modificadores$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Modificadores de Pozole' })).toBeVisible();
  await expect(grupoEn(page, 'Todo el platillo', 'Picoso')).toContainText('Hasta 1');
  await expect(grupoEn(page, 'Todo el platillo', 'Picoso')).toContainText('Opcional');
  await expect(seccion(page, 'Grande')).toContainText('Sin grupos.');
  await expect(grupoEn(page, 'Chica', 'Guisos')).toContainText('Elige 2');
  await expect(grupoEn(page, 'Chica', 'Guisos')).toContainText('Obligatorio');

  await page.getByRole('link', { name: 'Platillos de Pozoles' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/categorias\/c1\/platillos$/);
});

test('009/RF-23: agregar un grupo a todo el platillo y a una variante', async ({ page }) => {
  const api = await abrirPlatillo(page);

  await agregar(page, 'Grande', 'Salsas');
  await expect(grupoEn(page, 'Grande', 'Salsas')).toContainText('Elige 1 a 3');

  await agregar(page, 'Todo el platillo', 'Guisos');
  await expect(grupoEn(page, 'Todo el platillo', 'Guisos')).toBeVisible();
  await expect(seccion(page, 'Chica')).toContainText('Sin grupos.');

  expect(api.vinculos).toEqual([
    { destino: 'v1', cuerpo: { grupoId: 'g3' } },
    { destino: 'platillo', cuerpo: { grupoId: 'g2' } },
  ]);
});

test('009/RF-23: el selector no ofrece grupos ya vinculados a ese destino', async ({ page }) => {
  await abrirPlatillo(page);

  const opciones = page.getByLabel('Grupo', { exact: true }).locator('option');
  await page.getByLabel('Aplicar a').selectOption({ label: 'Todo el platillo' });
  await expect(opciones).toHaveText(['Guisos', 'Salsas']);
  await page.getByLabel('Aplicar a').selectOption({ label: 'Grande' });
  await expect(opciones).toHaveText(['Guisos', 'Salsas']);
  await page.getByLabel('Aplicar a').selectOption({ label: 'Chica' });
  await expect(opciones).toHaveText(['Salsas']);
});

test('009/RF-23: un 409 de redundancia se muestra como aviso', async ({ page }) => {
  await abrirPlatillo(page, 'El grupo ya aplica a todo el platillo');

  await agregar(page, 'Grande', 'Salsas');

  await expect(page.getByRole('alert')).toContainText('El grupo ya aplica a todo el platillo');
  await expect(seccion(page, 'Grande')).toContainText('Sin grupos.');
});

test('009/RF-22: desvincular quita el grupo sin confirmación', async ({ page }) => {
  const api = await abrirPlatillo(page);

  await grupoEn(page, 'Chica', 'Guisos').getByRole('button', { name: 'Desvincular' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(seccion(page, 'Chica')).toContainText('Sin grupos.');
  await grupoEn(page, 'Todo el platillo', 'Picoso').getByRole('button', { name: 'Desvincular' }).click();
  await expect(seccion(page, 'Todo el platillo')).toContainText('Sin grupos.');
  expect(api.desvinculos).toEqual([
    { destino: 'v2', grupoId: 'g2' },
    { destino: 'platillo', grupoId: 'g1' },
  ]);
});

test('009/RF-24: un platillo que no existe muestra Platillo no encontrado', async ({ page }) => {
  await abrirPlatillo(page, undefined, '/r/la-esquina/menu/platillos/no-existe/modificadores');

  await expect(page.getByText('Platillo no encontrado')).toBeVisible();
  await page.getByRole('link', { name: 'Categorías' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/categorias$/);
});

test('009/RF-24: otro rol vuelve al inicio de la pantalla de un platillo', async ({ page }) => {
  await simularGrupos(page, 'la-esquina', [PICOSO]);
  await entrar(page, 'cajero');
  await page.goto('/r/la-esquina/menu/platillos/p1/modificadores');

  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
});
