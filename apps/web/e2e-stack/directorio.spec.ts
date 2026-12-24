import { test, expect, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';

async function crearSucursal(page: Page, nombre: string, slugSucursal: string, whatsApp: string, prefijo: string) {
  await page.getByRole('button', { name: 'Nueva sucursal' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva sucursal' });
  await formulario.getByLabel('Nombre', { exact: true }).fill(nombre);
  await formulario.getByLabel('Dirección').fill(`Calle 1 #10, ${nombre}`);
  await formulario.getByLabel('Teléfono').fill('+525512345678');
  await formulario.getByLabel('Slug').fill(slugSucursal);
  await formulario.getByLabel('WhatsApp', { exact: true }).fill(whatsApp);
  await formulario.getByLabel('Prefijo').fill(prefijo);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('row', { name: new RegExp(nombre) })).toBeVisible();
}

test('008/RF-05: la portada pública muestra sólo las sucursales activas', async ({ page, browser }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-dir-${marca}`;
  const nombre = `Restaurante Directorio ${marca}`;
  const usuario = `admin.${marca}`;
  const clave = `Clave-${marca}`;
  // El WhatsApp es único en toda la plataforma: +52 y 10 dígitos derivados de la marca de tiempo.
  const digitosCentro = String(marca).slice(-10);
  const digitosNorte = String(marca + 1).slice(-10);

  // La plataforma crea el restaurante con su administrador.
  await page.goto('/plataforma/login');
  await page.getByLabel('Usuario').fill(adminUsuario);
  await page.getByLabel('Contraseña').fill(adminClave);
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/plataforma\/restaurantes$/);
  await page.getByRole('button', { name: 'Nuevo restaurante' }).click();

  const alta = page.getByRole('form', { name: 'Nuevo restaurante' });
  await alta.getByLabel('Nombre', { exact: true }).fill(nombre);
  await alta.getByLabel('Slug').fill(slug);
  await alta.getByLabel('Usuario administrador').fill(usuario);
  await alta.getByLabel('Contraseña del administrador').fill(clave);
  await alta.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByText(nombre)).toBeVisible();

  // El administrador entra en su restaurante y abre Sucursales.
  await page.goto(`/r/${slug}/login`);
  await page.getByLabel('Usuario', { exact: true }).fill(usuario);
  await page.getByLabel('Contraseña', { exact: true }).fill(clave);
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/inicio$`));

  await abrirSeccion(page, 'Sucursales');
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/sucursales$`));

  // Crea Centro y Norte y desactiva Norte.
  await crearSucursal(page, 'Centro', 'centro', `+52${digitosCentro}`, 'A');
  await crearSucursal(page, 'Norte', 'norte', `+52${digitosNorte}`, 'B');

  const filaNorte = page.getByRole('row', { name: /Norte/ });
  await filaNorte.getByRole('button', { name: 'Desactivar' }).click();
  const dialogo = page.getByRole('dialog', { name: '¿Desactivar Norte?' });
  await dialogo.getByRole('button', { name: 'Desactivar' }).click();
  await expect(filaNorte).toContainText('Inactiva');

  // Un visitante anónimo (contexto nuevo, sin sesión) abre la portada pública.
  const contextoPublico = await browser.newContext();
  try {
    const publica = await contextoPublico.newPage();
    await publica.goto(`/r/${slug}`);

    await expect(publica.getByRole('heading', { level: 1, name: 'Nuestras sucursales' })).toBeVisible();

    const centro = publica.getByRole('article', { name: 'Centro' });
    await expect(centro).toBeVisible();
    const enlace = centro.getByRole('link', { name: /^\+52 / });
    await expect(enlace).toHaveAttribute('href', `https://wa.me/52${digitosCentro}?text=Hola`);
    await expect(enlace).toHaveAttribute('target', '_blank');

    await expect(publica.getByRole('article', { name: 'Norte' })).toHaveCount(0);
    await expect(publica.getByText('Norte')).toHaveCount(0);
  } finally {
    await contextoPublico.close();
  }
});
