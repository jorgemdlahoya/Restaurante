import { test, expect, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';

// Flujo real de la feature 012 contra el sistema levantado con `docker compose up`:
// el cliente abre el menú público de una sucursal abierta, arma un pedido y ve su cotización.

const DIAS = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'];

// Fila de la tabla cuya celda Nombre es exactamente `nombre`.
function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

async function crearCategoria(page: Page, nombre: string, orden: string) {
  await page.getByRole('button', { name: 'Nueva categoría' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva categoría' });
  await formulario.getByLabel('Nombre', { exact: true }).fill(nombre);
  await formulario.getByLabel('Orden').fill(orden);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(fila(page, nombre)).toBeVisible();
}

async function crearPlatillo(page: Page, nombre: string, precio: string) {
  await page.getByRole('button', { name: 'Nuevo platillo' }).click();
  const formulario = page.getByRole('form', { name: 'Nuevo platillo' });
  await formulario.getByLabel('Nombre', { exact: true }).fill(nombre);
  await formulario.getByLabel('Orden').fill('1');
  await formulario.getByLabel('Precio').fill(precio);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nuevo platillo' })).toHaveCount(0);
}

async function agregarVariante(page: Page, nombre: string, precio: string) {
  await page.getByRole('button', { name: 'Nueva variante' }).click();
  const alta = page.getByRole('form', { name: 'Nueva variante' });
  await alta.getByLabel('Nombre', { exact: true }).fill(nombre);
  await alta.getByLabel('Precio').fill(precio);
  await alta.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nueva variante' })).toHaveCount(0);
  await expect(fila(page, nombre)).toBeVisible();
}

test('012/RF-12: el cliente arma un pedido desde el menú público', async ({ page, browser }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-menu-${marca}`;
  const nombreRestaurante = `Restaurante Menú ${marca}`;
  const usuario = `admin.${marca}`;
  const clave = `Clave-${marca}`;
  // El WhatsApp es único en toda la plataforma: +52 y 10 dígitos derivados de la marca de tiempo.
  const whatsApp = `+52${String(marca).slice(-10)}`;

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

  // El administrador entra y crea la sucursal Centro, abierta todo el día.
  await page.goto(`/r/${slug}/login`);
  await page.getByLabel('Usuario', { exact: true }).fill(usuario);
  await page.getByLabel('Contraseña', { exact: true }).fill(clave);
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/inicio$`));
  await abrirSeccion(page, 'Sucursales');
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/sucursales$`));

  await page.getByRole('button', { name: 'Nueva sucursal' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva sucursal' });
  await formulario.getByLabel('Nombre', { exact: true }).fill('Centro');
  await formulario.getByLabel('Dirección').fill('Calle 1 #10, Centro');
  await formulario.getByLabel('Teléfono').fill('+525512345678');
  await formulario.getByLabel('Slug').fill('centro');
  await formulario.getByLabel('WhatsApp', { exact: true }).fill(whatsApp);
  await formulario.getByLabel('Prefijo').fill('A');
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  const filaCentro = page.getByRole('row', { name: /Centro/ });
  await expect(filaCentro).toBeVisible();

  await filaCentro.getByRole('link', { name: 'Ver horario' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/sucursales/centro$`));
  // El modelo no admite 24 h (apertura y cierre no pueden ser iguales). Riesgo: un horario 00:00–23:59 deja un
  // minuto cerrado al día. Se usa un horario que cruza medianoche cuyo único minuto cerrado cae 12 h lejos de la
  // hora actual en la zona de la sucursal (por defecto America/Mexico_City), así que nunca coincide con la prueba.
  const horaLocal = Number(
    new Intl.DateTimeFormat('en-GB', { timeZone: 'America/Mexico_City', hour: '2-digit', hourCycle: 'h23' }).format(new Date()),
  );
  const horaCerrada = String((horaLocal + 12) % 24).padStart(2, '0');
  for (const dia of DIAS) {
    await page.getByLabel(`Cerrado el ${dia}`).setChecked(false);
    await page.getByLabel(`Apertura del ${dia}`).fill(`${horaCerrada}:01`);
    await page.getByLabel(`Cierre del ${dia}`).fill(`${horaCerrada}:00`);
  }
  const guardado = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/horario'));
  await page.getByRole('button', { name: 'Guardar horario' }).click();
  expect((await guardado).ok()).toBe(true);
  await expect(page.getByText('Horario guardado.')).toBeVisible();

  // Categorías y platillos: Agua de jamaica (33.33) y Pozole (Chico 95.00, Grande 120.00).
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Bebidas', '1');
  await crearCategoria(page, 'Pozoles', '2');

  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Agua de jamaica', '33.33');

  await page.goto(`/r/${slug}/menu/categorias`);
  await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');
  await fila(page, 'Pozole').getByRole('link', { name: 'Variantes' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Variantes de Pozole' })).toBeVisible();
  await agregarVariante(page, 'Chico', '95');
  await agregarVariante(page, 'Grande', '120');
  // Con la variante inicial Regular eliminada quedan sólo Chico y Grande (el platillo es configurable).
  await fila(page, 'Regular').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Regular?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(fila(page, 'Regular')).toHaveCount(0);

  // El cliente (contexto nuevo, sin sesión) abre la portada y pulsa Pedir en línea.
  const contextoPublico = await browser.newContext();
  try {
    const cliente = await contextoPublico.newPage();
    await cliente.goto(`/r/${slug}`);
    await cliente.getByRole('article', { name: 'Centro' }).getByRole('link', { name: 'Pedir en línea' }).click();
    await expect(cliente).toHaveURL(new RegExp(`/r/${slug}/s/centro$`));
    await expect(cliente.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();

    const agua = cliente.getByRole('article', { name: 'Agua de jamaica' });
    const pozole = cliente.getByRole('article', { name: 'Pozole' });
    await expect(agua).toBeVisible();
    await expect(agua).toContainText('$33.33');
    await expect(pozole).toBeVisible();
    await expect(pozole).toContainText('Desde $95.00');

    // Agrega 3 aguas y ve la cotización.
    for (let i = 0; i < 3; i++) {
      await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    }
    await expect(cliente.getByText('Total a pagar')).toBeVisible();
    await expect(cliente.getByText('$99.99').first()).toBeVisible();
    await expect(cliente.getByText('3 artículos')).toBeVisible();

    // Continúa a "Tu pedido".
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente).toHaveURL(new RegExp(`/r/${slug}/s/centro/pedido$`));
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    const lineaAgua = cliente.getByRole('row').filter({ hasText: 'Agua de jamaica' });
    await expect(lineaAgua).toBeVisible();
    await expect(lineaAgua).toContainText('$99.99');
    await expect(cliente.getByRole('table')).toContainText('$99.99');
  } finally {
    await contextoPublico.close();
  }
});
