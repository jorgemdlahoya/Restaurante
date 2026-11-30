import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { grupo, simularGrupos, type GrupoSimulado } from './apiSimuladaModificadores';
import { opcion, simularOpciones, type OpcionSimulada } from './apiSimuladaOpciones';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

// Feature 011: pantalla de opciones de un grupo (T-06).

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' });

const AVISO_2_DE_1 = 'Este grupo pide elegir 2 y sólo tiene 1 opción activa: no se muestra a los clientes.';
const AVISO_1_DE_0 = 'Este grupo pide elegir 1 y sólo tiene 0 opciones activas: no se muestra a los clientes.';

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

async function abrirOpciones(page: Page, grupos: GrupoSimulado[], opciones: OpcionSimulada[], grupoId: string) {
  const apiGrupos = await simularGrupos(page, 'la-esquina', grupos);
  const api = await simularOpciones(page, 'la-esquina', apiGrupos.grupos, opciones);
  await entrar(page);
  await page.goto(`/r/la-esquina/menu/modificadores/${grupoId}/opciones`);
  return { ...api, grupos: apiGrupos.grupos };
}

function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

function filasDeDatos(page: Page) {
  return page.getByRole('row').filter({ has: page.getByRole('cell') });
}

test('011/RF-14: el catálogo muestra opciones activas, Incompleto y la acción Opciones', async ({ page }) => {
  const picoso = grupo({ id: 'g1', nombre: 'Picoso', minimo: 0, maximo: 1, platillosQueLoUsan: 2, opcionesActivas: 3 });
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 2, maximo: 2, opcionesActivas: 1 });
  const apiGrupos = await simularGrupos(page, 'la-esquina', [picoso, guisos]);
  await simularOpciones(page, 'la-esquina', apiGrupos.grupos, [
    opcion({ id: 'o1', grupoId: 'g2', nombre: 'Tinga' }),
  ]);
  await entrar(page);
  await page.goto('/r/la-esquina/menu/modificadores');

  await expect(page.getByRole('columnheader', { name: 'Opciones', exact: true })).toBeVisible();
  await expect(fila(page, 'Picoso').getByRole('cell', { name: /^3(\s|$)/ })).toBeVisible();
  await expect(fila(page, 'Picoso')).not.toContainText('Incompleto');
  await expect(fila(page, 'Guisos')).toContainText('Incompleto');

  await fila(page, 'Guisos').getByRole('link', { name: 'Opciones' }).click();

  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/modificadores\/g2\/opciones$/);
  await expect(page.getByRole('heading', { level: 1, name: /Opciones de Guisos/ })).toBeVisible();
});

test('011/RF-15: la pantalla muestra la regla, las opciones ordenadas y el costo con formato', async ({ page }) => {
  const picoso = grupo({ id: 'g1', nombre: 'Picoso', minimo: 0, maximo: 1, opcionesActivas: 3 });
  await abrirOpciones(
    page,
    [picoso],
    [
      opcion({ id: 'o1', grupoId: 'g1', nombre: 'Huevo extra', precioExtra: 10.5, orden: 2 }),
      opcion({ id: 'o2', grupoId: 'g1', nombre: 'Sin cebolla', precioExtra: 0, orden: 1 }),
      opcion({ id: 'o3', grupoId: 'g1', nombre: 'Aguacate', precioExtra: 15, orden: 1 }),
    ],
    'g1',
  );

  await expect(page.getByRole('heading', { level: 1, name: /Opciones de Picoso/ })).toBeVisible();
  await expect(page.getByText('Hasta 1')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Grupos de modificadores' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Nueva opción' })).toBeVisible();
  for (const columna of ['Orden', 'Nombre', 'Costo extra', 'Estado', 'Acciones']) {
    await expect(page.getByRole('columnheader', { name: columna, exact: true })).toBeVisible();
  }
  await expect(filasDeDatos(page)).toHaveCount(3);
  await expect(filasDeDatos(page).nth(0)).toContainText('Aguacate');
  await expect(filasDeDatos(page).nth(1)).toContainText('Sin cebolla');
  await expect(filasDeDatos(page).nth(2)).toContainText('Huevo extra');
  await expect(fila(page, 'Huevo extra')).toContainText('$10.50');
  await expect(fila(page, 'Aguacate')).toContainText('$15.00');
  await expect(fila(page, 'Sin cebolla')).toContainText('Sin costo');
  await expect(fila(page, 'Huevo extra').getByRole('cell', { name: 'Activa', exact: true })).toBeVisible();
  await expect(page.getByText(/no se muestra a los clientes/)).toHaveCount(0);

  await page.getByRole('link', { name: 'Grupos de modificadores' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/modificadores$/);
});

test('011/RF-15: un grupo incompleto muestra el aviso en singular y plural', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 2, maximo: 2, opcionesActivas: 1 });
  const vacio = grupo({ id: 'g3', nombre: 'Salsas', minimo: 0, maximo: 3, opcionesActivas: 0 });
  await abrirOpciones(page, [guisos, vacio], [opcion({ id: 'o1', grupoId: 'g2', nombre: 'Tinga' })], 'g2');

  await expect(page.getByText(AVISO_2_DE_1)).toBeVisible();

  await page.goto('/r/la-esquina/menu/modificadores/g3/opciones');
  await expect(page.getByRole('heading', { level: 1, name: /Opciones de Salsas/ })).toBeVisible();
  await expect(page.getByText(AVISO_1_DE_0)).toBeVisible();
});

test('011/RF-17: desactivar una opción actualiza la tabla y hace aparecer el aviso', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 2, maximo: 2, opcionesActivas: 2 });
  const api = await abrirOpciones(
    page,
    [guisos],
    [
      opcion({ id: 'o1', grupoId: 'g2', nombre: 'Tinga', orden: 1 }),
      opcion({ id: 'o2', grupoId: 'g2', nombre: 'Chicharrón', orden: 2 }),
    ],
    'g2',
  );
  await expect(fila(page, 'Tinga').getByRole('cell', { name: 'Activa', exact: true })).toBeVisible();
  await expect(page.getByText(/no se muestra a los clientes/)).toHaveCount(0);

  await fila(page, 'Tinga').getByRole('button', { name: 'Desactivar' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(fila(page, 'Tinga').getByRole('cell', { name: 'Inactiva', exact: true })).toBeVisible();
  await expect(fila(page, 'Tinga').getByRole('button', { name: 'Activar' })).toBeVisible();
  await expect(page.getByText(AVISO_2_DE_1)).toBeVisible();
  expect(api.cambiosDeEstado).toEqual([{ id: 'o1', cuerpo: { activa: false } }]);

  await page.getByRole('link', { name: 'Grupos de modificadores' }).click();
  await expect(fila(page, 'Guisos')).toContainText('Incompleto');

  await fila(page, 'Guisos').getByRole('link', { name: 'Opciones' }).click();
  await fila(page, 'Tinga').getByRole('button', { name: 'Activar' }).click();

  await expect(fila(page, 'Tinga').getByRole('cell', { name: 'Activa', exact: true })).toBeVisible();
  await expect(page.getByText(/no se muestra a los clientes/)).toHaveCount(0);
  expect(api.cambiosDeEstado.at(-1)).toEqual({ id: 'o1', cuerpo: { activa: true } });
});

test('011/RF-17: eliminar pide confirmación y quita la fila', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 0, maximo: 2, opcionesActivas: 2 });
  const api = await abrirOpciones(
    page,
    [guisos],
    [
      opcion({ id: 'o1', grupoId: 'g2', nombre: 'Tinga', orden: 1 }),
      opcion({ id: 'o2', grupoId: 'g2', nombre: 'Chicharrón', orden: 2 }),
    ],
    'g2',
  );

  await fila(page, 'Tinga').getByRole('button', { name: 'Eliminar' }).click();
  const dialogo = page.getByRole('dialog', { name: '¿Eliminar Tinga?' });
  await expect(dialogo).toContainText('No se podrá recuperar. Si sólo quieres ocultarla, desactívala.');
  await dialogo.getByRole('button', { name: 'Cancelar' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(fila(page, 'Tinga')).toHaveCount(1);
  expect(api.eliminaciones).toEqual([]);

  await fila(page, 'Tinga').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Tinga?' }).getByRole('button', { name: 'Eliminar' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(fila(page, 'Tinga')).toHaveCount(0);
  await expect(filasDeDatos(page)).toHaveCount(1);
  expect(api.eliminaciones).toEqual(['o1']);
});

test('011/RF-18: otro rol vuelve al inicio', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 0, maximo: 2 });
  const apiGrupos = await simularGrupos(page, 'la-esquina', [guisos]);
  await simularOpciones(page, 'la-esquina', apiGrupos.grupos, []);
  await entrar(page, 'cajero');

  await page.goto('/r/la-esquina/menu/modificadores/g2/opciones');

  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
});

test('011/RF-18: un grupo que no existe muestra Grupo no encontrado', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 0, maximo: 2 });
  await abrirOpciones(page, [guisos], [], 'no-existe');

  await expect(page.getByText('Grupo no encontrado')).toBeVisible();
  await page.getByRole('link', { name: 'Grupos de modificadores' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/menu\/modificadores$/);
});

// T-07: formulario de opción.

const ERROR_COSTO = 'El costo extra debe ser un número de 0 a 99,999.99 con hasta 2 decimales';
const ERROR_ORDEN = 'El orden debe ser un entero mayor o igual que 1';

test('011/RF-16: el alta valida en el navegador y crea la opción', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 0, maximo: 2, opcionesActivas: 0 });
  const api = await abrirOpciones(page, [guisos], [], 'g2');

  await page.getByRole('button', { name: 'Nueva opción' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva opción' });
  await formulario.getByLabel('Nombre').fill('Huevo extra');
  await expect(formulario.getByText('11/24')).toBeVisible();
  await formulario.getByLabel('Costo extra').fill('1.005');
  await formulario.getByLabel('Orden').fill('1');
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(formulario.getByText(ERROR_COSTO)).toBeVisible();

  await formulario.getByLabel('Costo extra').fill('10.5');
  await formulario.getByLabel('Orden').fill('0');
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(formulario.getByText(ERROR_ORDEN)).toBeVisible();
  await expect(formulario.getByText(ERROR_COSTO)).toHaveCount(0);
  expect(api.altas).toEqual([]);

  await formulario.getByLabel('Orden').fill('1');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.getByRole('form')).toHaveCount(0);
  await expect(fila(page, 'Huevo extra')).toContainText('$10.50');
  expect(api.altas).toEqual([{ grupoId: 'g2', cuerpo: { nombre: 'Huevo extra', precioExtra: 10.5, orden: 1 } }]);
});

test('011/RF-16: editar cambia el costo', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 0, maximo: 2, opcionesActivas: 1 });
  const api = await abrirOpciones(page, [guisos], [opcion({ id: 'o1', grupoId: 'g2', nombre: 'Tinga', orden: 3 })], 'g2');
  await expect(fila(page, 'Tinga')).toContainText('Sin costo');

  await fila(page, 'Tinga').getByRole('button', { name: 'Editar' }).click();
  const formulario = page.getByRole('form', { name: 'Editar Tinga' });
  await expect(formulario.getByLabel('Nombre')).toHaveValue('Tinga');
  await expect(formulario.getByLabel('Orden')).toHaveValue('3');
  await formulario.getByLabel('Costo extra').fill('12.5');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.getByRole('form')).toHaveCount(0);
  await expect(fila(page, 'Tinga')).toContainText('$12.50');
  expect(api.ediciones).toEqual([{ id: 'o1', cuerpo: { nombre: 'Tinga', precioExtra: 12.5, orden: 3 } }]);
});

test('011/RF-16: un nombre repetido muestra el 409 junto al campo', async ({ page }) => {
  const guisos = grupo({ id: 'g2', nombre: 'Guisos', minimo: 0, maximo: 2, opcionesActivas: 1 });
  const api = await abrirOpciones(page, [guisos], [opcion({ id: 'o1', grupoId: 'g2', nombre: 'Tinga' })], 'g2');

  await page.getByRole('button', { name: 'Nueva opción' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva opción' });
  await formulario.getByLabel('Nombre').fill(' tinga ');
  await formulario.getByLabel('Costo extra').fill('0');
  await formulario.getByLabel('Orden').fill('2');
  await formulario.getByRole('button', { name: 'Guardar' }).click();

  await expect(formulario.getByText('Ya existe una opción con ese nombre en este grupo')).toBeVisible();
  expect(api.altas).toHaveLength(1);
  await expect(filasDeDatos(page)).toHaveCount(1);
});
