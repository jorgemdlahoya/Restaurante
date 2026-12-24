import { test, expect, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';

// Flujo real de la feature 013 contra el sistema levantado con `docker compose up`:
// el administrador arma un platillo con variantes y modificadores y el cliente lo configura
// en el panel "Elegir", lo agrega al pedido y lo ve en "Tu pedido".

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

// Crea un grupo en el catálogo de Modificadores y le agrega sus opciones (nombre, costo extra).
async function crearGrupo(
  page: Page,
  slug: string,
  nombre: string,
  minimo: string,
  maximo: string,
  opciones: { nombre: string; costo: string }[],
) {
  await page.goto(`/r/${slug}/menu/modificadores`);
  await page.getByRole('button', { name: 'Nuevo grupo' }).click();
  const nuevoGrupo = page.getByRole('form', { name: 'Nuevo grupo' });
  await nuevoGrupo.getByLabel('Nombre', { exact: true }).fill(nombre);
  await nuevoGrupo.getByLabel('Mínimo').fill(minimo);
  await nuevoGrupo.getByLabel('Máximo').fill(maximo);
  await nuevoGrupo.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nuevo grupo' })).toHaveCount(0);
  await expect(fila(page, nombre)).toBeVisible();

  await fila(page, nombre).getByRole('link', { name: 'Opciones' }).click();
  await expect(page.getByRole('heading', { level: 1, name: new RegExp(`Opciones de ${nombre}`) })).toBeVisible();
  let orden = 1;
  for (const o of opciones) {
    await page.getByRole('button', { name: 'Nueva opción' }).click();
    const formulario = page.getByRole('form', { name: 'Nueva opción' });
    await formulario.getByLabel('Nombre', { exact: true }).fill(o.nombre);
    await formulario.getByLabel('Costo extra').fill(o.costo);
    await formulario.getByLabel('Orden').fill(String(orden++));
    await formulario.getByRole('button', { name: 'Guardar' }).click();
    await expect(page.getByRole('form', { name: 'Nueva opción' })).toHaveCount(0);
    await expect(fila(page, o.nombre)).toBeVisible();
  }
}

// Vincula un grupo al platillo (destino "Todo el platillo") o a una variante, desde "Modificadores" del platillo.
async function vincularGrupo(page: Page, destino: string, grupo: string) {
  await page.getByLabel('Aplicar a').selectOption({ label: destino });
  await page.getByLabel('Grupo', { exact: true }).selectOption({ label: grupo });
  await page.getByRole('button', { name: 'Agregar grupo' }).click();
  const seccion = page.getByRole('region', { name: destino, exact: true });
  await expect(seccion.getByRole('listitem').filter({ hasText: grupo })).toBeVisible();
}

test('013/RF-10: el cliente configura un platillo y lo ve en Tu pedido', async ({ page, browser }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-elec-${marca}`;
  const nombreRestaurante = `Restaurante Elección ${marca}`;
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

  // El administrador entra y crea la sucursal Centro.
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
  // El modelo no admite 24 h: se usa un horario que cruza medianoche cuyo único minuto cerrado cae 12 h lejos de
  // la hora actual en la zona de la sucursal (por defecto America/Mexico_City), así que nunca coincide con la prueba.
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

  // Pozole con las variantes Chico (95.00) y Grande (120.00).
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Pozoles', '1');
  await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');
  await fila(page, 'Pozole').getByRole('link', { name: 'Variantes' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Variantes de Pozole' })).toBeVisible();
  await agregarVariante(page, 'Chico', '95');
  await agregarVariante(page, 'Grande', '120');
  await fila(page, 'Regular').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Regular?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(fila(page, 'Regular')).toHaveCount(0);

  // Grupos: Salsa (de 1 a 1; Verde y Roja sin costo) y Extras (hasta 2; Queso $10.00).
  await crearGrupo(page, slug, 'Salsa', '1', '1', [
    { nombre: 'Verde', costo: '0' },
    { nombre: 'Roja', costo: '0' },
  ]);
  await crearGrupo(page, slug, 'Extras', '0', '2', [{ nombre: 'Queso', costo: '10' }]);

  // Salsa a todo el platillo; Extras sólo a la variante Grande.
  await page.goto(`/r/${slug}/menu/categorias`);
  await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
  await fila(page, 'Pozole').getByRole('link', { name: 'Modificadores' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Modificadores de Pozole' })).toBeVisible();
  await vincularGrupo(page, 'Todo el platillo', 'Salsa');
  await vincularGrupo(page, 'Grande', 'Extras');

  // El cliente (contexto nuevo, sin sesión) abre la sucursal y configura el Pozole.
  const contextoPublico = await browser.newContext();
  try {
    const cliente = await contextoPublico.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await expect(cliente.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();

    await cliente.getByRole('article', { name: 'Pozole' }).getByRole('button', { name: 'Elegir Pozole' }).click();
    const panel = cliente.getByRole('dialog', { name: 'Pozole' });
    await expect(panel).toBeVisible();

    await panel.getByRole('radio', { name: /Grande/ }).check();
    await panel.getByRole('group', { name: /Salsa/ }).getByRole('radio', { name: /Roja/ }).check();
    await panel.getByRole('group', { name: /Extras/ }).getByRole('checkbox', { name: /Queso/ }).check();
    await expect(panel).toContainText('$130.00');
    await panel.getByRole('button', { name: 'Agregar uno', exact: true }).click();
    await expect(panel).toContainText('$260.00');
    await panel.getByRole('button', { name: 'Agregar al pedido' }).click();
    await expect(cliente.getByRole('dialog')).toHaveCount(0);

    // La barra suma la línea configurada.
    await expect(cliente.getByText('2 artículos')).toBeVisible();
    await expect(cliente.getByText('$260.00').first()).toBeVisible();

    // "Tu pedido" muestra la configuración bajo el nombre.
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente).toHaveURL(new RegExp(`/r/${slug}/s/centro/pedido$`));
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    const linea = cliente.getByRole('row').filter({ hasText: 'Pozole' });
    await expect(linea).toBeVisible();
    await expect(linea).toContainText('Grande · Salsa: Roja · Extras: Queso');
    await expect(linea).toContainText('$260.00');
  } finally {
    await contextoPublico.close();
  }
});
