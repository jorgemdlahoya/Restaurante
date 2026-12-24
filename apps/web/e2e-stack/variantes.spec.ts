import { test, expect, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';

// Flujo real de la feature 007 contra el sistema levantado con `docker compose up`:
// el administrador general crea un platillo con precio, agrega una variante y no puede
// eliminar la última.

function filasDeDatos(page: Page) {
  return page.getByRole('row').filter({ has: page.getByRole('cell') });
}

// Fila de la tabla cuya celda Nombre es exactamente `nombre`.
function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

test('007/RF-10: el administrador general crea un platillo con precio, agrega una variante y no puede eliminar la última', async ({ page }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-var-${marca}`;
  const nombreRestaurante = `Restaurante Variantes ${marca}`;
  const usuario = `admin.${marca}`;
  const clave = `Clave-${marca}`;

  // La plataforma crea el restaurante con su administrador.
  await page.goto('/plataforma/login');
  await page.getByLabel('Usuario').fill(adminUsuario);
  await page.getByLabel('Contraseña').fill(adminClave);
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/plataforma\/restaurantes$/);
  await page.getByRole('button', { name: 'Nuevo restaurante' }).click();

  const altaRestaurante = page.getByRole('form', { name: 'Nuevo restaurante' });
  await altaRestaurante.getByLabel('Nombre', { exact: true }).fill(nombreRestaurante);
  await altaRestaurante.getByLabel('Slug').fill(slug);
  await altaRestaurante.getByLabel('Usuario administrador').fill(usuario);
  await altaRestaurante.getByLabel('Contraseña del administrador').fill(clave);
  await altaRestaurante.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByText(nombreRestaurante)).toBeVisible();

  // El administrador entra en su restaurante y abre Menú.
  await page.goto(`/r/${slug}/login`);
  await page.getByLabel('Usuario').fill(usuario);
  await page.getByLabel('Contraseña').fill(clave);
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/inicio$`));
  await abrirSeccion(page, 'Menú');
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/menu/categorias$`));

  // Crea la categoría Bebidas y su platillo con precio.
  await page.getByRole('button', { name: 'Nueva categoría' }).click();
  const nuevaCategoria = page.getByRole('form', { name: 'Nueva categoría' });
  await nuevaCategoria.getByLabel('Nombre', { exact: true }).fill('Bebidas');
  await nuevaCategoria.getByLabel('Orden').fill('1');
  await nuevaCategoria.getByRole('button', { name: 'Guardar' }).click();
  await expect(fila(page, 'Bebidas')).toBeVisible();

  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await page.getByRole('button', { name: 'Nuevo platillo' }).click();
  const formulario = page.getByRole('form', { name: 'Nuevo platillo' });
  await formulario.getByLabel('Nombre', { exact: true }).fill('Agua de horchata');
  await formulario.getByLabel('Orden').fill('1');
  await formulario.getByLabel('Precio').fill('25');
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nuevo platillo' })).toHaveCount(0);

  // Su variante inicial Regular vale el precio del alta.
  await fila(page, 'Agua de horchata').getByRole('link', { name: 'Variantes' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Variantes de Agua de horchata' })).toBeVisible();
  await expect(fila(page, 'Regular')).toContainText('$25.00');

  // Agrega 1 litro; queda después de Regular (orden por precio).
  await page.getByRole('button', { name: 'Nueva variante' }).click();
  const alta = page.getByRole('form', { name: 'Nueva variante' });
  await alta.getByLabel('Nombre', { exact: true }).fill('1 litro');
  await alta.getByLabel('Precio').fill('45.50');
  await alta.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nueva variante' })).toHaveCount(0);
  await expect(fila(page, '1 litro')).toContainText('$45.50');
  await expect(filasDeDatos(page)).toHaveCount(2);
  await expect(filasDeDatos(page).nth(0)).toContainText('Regular');
  await expect(filasDeDatos(page).nth(1)).toContainText('1 litro');

  // Elimina Regular confirmando.
  await fila(page, 'Regular').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Regular?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(fila(page, 'Regular')).toHaveCount(0);

  // La última variante no se puede eliminar.
  await fila(page, '1 litro').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar 1 litro?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(page.getByRole('alert')).toContainText('No se puede eliminar la única variante del platillo');
  await expect(fila(page, '1 litro')).toBeVisible();
});
