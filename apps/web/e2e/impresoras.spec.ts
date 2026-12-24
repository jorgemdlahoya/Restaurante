import { expect, test, type Page } from '@playwright/test';
import { abrirMenu, abrirSeccion } from './navegacion';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { impresora, simularImpresoras } from './apiSimuladaImpresoras';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' });
const NORTE = sucursal({ id: 's2', nombre: 'Norte', slug: 'norte' });
const AVISO_CODIGO = 'Cópialo ahora en la app de impresión: no se volverá a mostrar.';

async function entrar(page: Page, rol: string, sucursales: { slug: string; nombre: string }[] = []) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol, sucursales });
  await simularSucursales(page, 'la-esquina', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

function fila(page: Page, nombre: string) {
  return page.getByRole('listitem', { name: nombre, exact: true });
}

test('021/RF-09: el administrador agrega una impresora, ve el código una sola vez y aparece en la lista', async ({ page }) => {
  const api = await simularImpresoras(page, 'la-esquina', {
    centro: [impresora({ id: 'i1', nombre: 'Teléfono cocina', estaciones: ['Cocina'] })],
    norte: [],
  });
  await entrar(page, 'administrador_sucursal', [{ slug: 'centro', nombre: 'Centro' }]);

  await abrirSeccion(page, 'Impresoras');

  await expect(page).toHaveURL(/\/r\/la-esquina\/impresoras$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Impresoras' })).toBeVisible();
  await expect(fila(page, 'Teléfono cocina')).toContainText('58 mm');
  await expect(fila(page, 'Teléfono cocina')).toContainText('Cocina');

  await page.getByRole('button', { name: 'Agregar impresora' }).click();
  await expect(page.getByRole('radio', { name: '58 mm' })).toBeChecked();
  await expect(page.getByRole('checkbox', { name: 'Mostrador' })).toBeChecked();
  await expect(page.getByRole('checkbox', { name: 'Cocina' })).toBeChecked();
  await page.getByLabel('Nombre').fill('Teléfono mostrador');
  await page.getByRole('button', { name: 'Guardar' }).click();

  const dialogo = page.getByRole('dialog', { name: 'Código de vinculación' });
  await expect(dialogo).toBeVisible();
  await expect(dialogo).toContainText('codigo-1');
  await expect(dialogo).toContainText(AVISO_CODIGO);
  await expect(dialogo.getByRole('button', { name: 'Copiar' })).toBeVisible();
  await dialogo.getByRole('button', { name: 'Listo' }).click();

  await expect(dialogo).toHaveCount(0);
  await expect(page.getByText('codigo-1')).toHaveCount(0);
  await expect(fila(page, 'Teléfono mostrador')).toContainText('Mostrador');
  await expect(fila(page, 'Teléfono mostrador')).toContainText('Cocina');
  expect(api.escrituras[0]).toMatchObject({
    metodo: 'POST',
    sucursal: 'centro',
    cuerpo: { nombre: 'Teléfono mostrador', ancho: 58, estaciones: ['Mostrador', 'Cocina'] },
  });
});

test('021/RF-09: un nombre repetido muestra el error del servidor y no cierra el formulario', async ({ page }) => {
  await simularImpresoras(page, 'la-esquina', { centro: [impresora({ id: 'i1', nombre: 'Teléfono cocina' })] });
  await entrar(page, 'administrador_sucursal', [{ slug: 'centro', nombre: 'Centro' }]);
  await page.goto('/r/la-esquina/impresoras');

  await page.getByRole('button', { name: 'Agregar impresora' }).click();
  await page.getByLabel('Nombre').fill('teléfono COCINA');
  await page.getByRole('button', { name: 'Guardar' }).click();

  await expect(page.getByText('Ya existe una impresora con ese nombre en la sucursal.')).toBeVisible();
  await expect(page.getByRole('dialog', { name: 'Código de vinculación' })).toHaveCount(0);
  await expect(page.getByLabel('Nombre')).toHaveValue('teléfono COCINA');
});

test('021/RF-09: edita el ancho y las estaciones', async ({ page }) => {
  const api = await simularImpresoras(page, 'la-esquina', { centro: [impresora({ id: 'i1', nombre: 'Teléfono cocina' })] });
  await entrar(page, 'administrador_sucursal', [{ slug: 'centro', nombre: 'Centro' }]);
  await page.goto('/r/la-esquina/impresoras');

  await fila(page, 'Teléfono cocina').getByRole('button', { name: 'Editar' }).click();
  await expect(page.getByLabel('Nombre')).toHaveValue('Teléfono cocina');
  await page.getByRole('radio', { name: '80 mm' }).check();
  await page.getByRole('checkbox', { name: 'Mostrador' }).uncheck();
  await page.getByRole('button', { name: 'Guardar' }).click();

  await expect(fila(page, 'Teléfono cocina')).toContainText('80 mm');
  await expect(fila(page, 'Teléfono cocina')).not.toContainText('Mostrador');
  await expect(page.getByRole('dialog', { name: 'Código de vinculación' })).toHaveCount(0);
  expect(api.escrituras[0]).toMatchObject({
    metodo: 'PUT',
    ruta: 'impresoras/i1',
    cuerpo: { nombre: 'Teléfono cocina', ancho: 80, estaciones: ['Cocina'] },
  });
});

test('021/RF-09: regenerar pide confirmación y muestra el código nuevo', async ({ page }) => {
  const api = await simularImpresoras(page, 'la-esquina', { centro: [impresora({ id: 'i1', nombre: 'Teléfono cocina' })] });
  await entrar(page, 'administrador_general');
  await page.goto('/r/la-esquina/impresoras');
  await page.getByLabel('Sucursal').selectOption({ label: 'Centro' });

  await fila(page, 'Teléfono cocina').getByRole('button', { name: 'Regenerar código' }).click();
  const confirmacion = page.getByRole('alertdialog');
  await expect(confirmacion).toContainText(
    '¿Regenerar el código de Teléfono cocina? El teléfono dejará de imprimir hasta que captures el nuevo.',
  );
  await confirmacion.getByRole('button', { name: 'Cancelar' }).click();
  await expect(confirmacion).toHaveCount(0);
  expect(api.escrituras).toHaveLength(0);

  await fila(page, 'Teléfono cocina').getByRole('button', { name: 'Regenerar código' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Regenerar' }).click();

  const dialogo = page.getByRole('dialog', { name: 'Código de vinculación' });
  await expect(dialogo).toContainText('codigo-1');
  await expect(dialogo).toContainText(AVISO_CODIGO);
  expect(api.escrituras[0]).toMatchObject({ metodo: 'POST', ruta: 'impresoras/i1/codigo' });
});

test('021/RF-09: dar de baja pide confirmación y la quita de la lista', async ({ page }) => {
  await simularImpresoras(page, 'la-esquina', {
    centro: [impresora({ id: 'i1', nombre: 'Teléfono cocina' }), impresora({ id: 'i2', nombre: 'Teléfono mostrador' })],
  });
  await entrar(page, 'administrador_sucursal', [{ slug: 'centro', nombre: 'Centro' }]);
  await page.goto('/r/la-esquina/impresoras');

  await fila(page, 'Teléfono cocina').getByRole('button', { name: 'Dar de baja' }).click();
  const confirmacion = page.getByRole('alertdialog');
  await expect(confirmacion).toContainText('¿Dar de baja Teléfono cocina? El teléfono dejará de imprimir.');
  await confirmacion.getByRole('button', { name: 'Dar de baja' }).click();

  await expect(fila(page, 'Teléfono cocina')).toHaveCount(0);
  await expect(fila(page, 'Teléfono mostrador')).toBeVisible();
});

test('021/RF-09: el cajero no ve el enlace "Impresoras" en Inicio', async ({ page }) => {
  await entrar(page, 'cajero', [{ slug: 'centro', nombre: 'Centro' }]);

  const menu = await abrirMenu(page);
  await expect(menu.getByRole('link', { name: 'Agotados' })).toBeVisible();
  await expect(menu.getByRole('link', { name: 'Impresoras' })).toHaveCount(0);
});
