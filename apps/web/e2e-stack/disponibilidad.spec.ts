import { test, expect, type Page } from '@playwright/test';

// Flujo real de la feature 010 contra el sistema levantado con `docker compose up`:
// el administrador general agota un platillo en Centro y un cocinero asignado sólo a Norte,
// en otro contexto de navegador, lo sigue viendo disponible (el estado es por sucursal).

function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

/** Fila de un platillo (`Pozole rojo`) en la pantalla Agotados. */
function platillo(page: Page, nombre: string) {
  return page.getByRole('listitem', { name: nombre, exact: true });
}

test('010/RF-02: agotar un platillo en una sucursal no lo agota en otra', async ({ browser }) => {
  test.setTimeout(90_000);
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-agot-${marca}`;
  const nombreRestaurante = `Restaurante Agotados ${marca}`;
  const admin = { usuario: `admin.${marca}`, clave: `Clave-${marca}` };
  const cocinero = { usuario: `cocinero.${marca}`, clave: `Cocina-${marca}` };
  // El WhatsApp es único en toda la plataforma: +52 y 10 dígitos derivados de la marca de tiempo.
  const digitos = String(marca).slice(-10);
  const whatsAppCentro = `+52${digitos}`;
  const whatsAppNorte = `+52${String((Number(digitos) + 1) % 10_000_000_000).padStart(10, '0')}`;

  const contextoAdmin = await browser.newContext();
  const contextoCocinero = await browser.newContext();
  try {
    const page = await contextoAdmin.newPage();

    // La plataforma crea el restaurante con su administrador general.
    await page.goto('/plataforma/login');
    await page.getByLabel('Usuario', { exact: true }).fill(adminUsuario);
    await page.getByLabel('Contraseña', { exact: true }).fill(adminClave);
    await page.getByRole('button', { name: 'Iniciar sesión' }).click();
    await expect(page).toHaveURL(/\/plataforma\/restaurantes$/);
    await page.getByRole('button', { name: 'Nuevo restaurante' }).click();
    const alta = page.getByRole('form', { name: 'Nuevo restaurante' });
    await alta.getByLabel('Nombre', { exact: true }).fill(nombreRestaurante);
    await alta.getByLabel('Slug').fill(slug);
    await alta.getByLabel('Usuario administrador').fill(admin.usuario);
    await alta.getByLabel('Contraseña del administrador').fill(admin.clave);
    await alta.getByRole('button', { name: 'Guardar' }).click();
    await expect(page.getByText(nombreRestaurante)).toBeVisible();

    // El administrador general crea las sucursales Centro y Norte.
    await page.goto(`/r/${slug}/login`);
    await page.getByLabel('Usuario', { exact: true }).fill(admin.usuario);
    await page.getByLabel('Contraseña', { exact: true }).fill(admin.clave);
    await page.getByRole('button', { name: 'Iniciar sesión' }).click();
    await expect(page).toHaveURL(new RegExp(`/r/${slug}/inicio$`));
    await page.getByRole('link', { name: 'Sucursales' }).first().click();
    await expect(page).toHaveURL(new RegExp(`/r/${slug}/sucursales$`));
    const sucursales = [
      { nombre: 'Centro', slug: 'centro', whatsApp: whatsAppCentro, prefijo: 'A' },
      { nombre: 'Norte', slug: 'norte', whatsApp: whatsAppNorte, prefijo: 'B' },
    ];
    for (const s of sucursales) {
      await page.getByRole('button', { name: 'Nueva sucursal' }).click();
      const formulario = page.getByRole('form', { name: 'Nueva sucursal' });
      await formulario.getByLabel('Nombre', { exact: true }).fill(s.nombre);
      await formulario.getByLabel('Dirección').fill(`Calle 1 #10, ${s.nombre}`);
      await formulario.getByLabel('Teléfono').fill('+525512345678');
      await formulario.getByLabel('Slug').fill(s.slug);
      await formulario.getByLabel('WhatsApp', { exact: true }).fill(s.whatsApp);
      await formulario.getByLabel('Prefijo').fill(s.prefijo);
      await formulario.getByRole('button', { name: 'Guardar' }).click();
      await expect(page.getByRole('row', { name: new RegExp(s.nombre) })).toBeVisible();
    }

    // Crea una categoría y un platillo con precio.
    await page.goto(`/r/${slug}/menu/categorias`);
    await page.getByRole('button', { name: 'Nueva categoría' }).click();
    const nuevaCategoria = page.getByRole('form', { name: 'Nueva categoría' });
    await nuevaCategoria.getByLabel('Nombre', { exact: true }).fill('Pozoles');
    await nuevaCategoria.getByLabel('Orden').fill('1');
    await nuevaCategoria.getByRole('button', { name: 'Guardar' }).click();
    await expect(fila(page, 'Pozoles')).toBeVisible();
    await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
    await page.getByRole('button', { name: 'Nuevo platillo' }).click();
    const nuevoPlatillo = page.getByRole('form', { name: 'Nuevo platillo' });
    await nuevoPlatillo.getByLabel('Nombre', { exact: true }).fill('Pozole rojo');
    await nuevoPlatillo.getByLabel('Orden').fill('1');
    await nuevoPlatillo.getByLabel('Precio').fill('120');
    await nuevoPlatillo.getByRole('button', { name: 'Guardar' }).click();
    await expect(page.getByRole('form', { name: 'Nuevo platillo' })).toHaveCount(0);

    // Crea un cocinero asignado sólo a Norte.
    await page.goto(`/r/${slug}/usuarios`);
    await page.getByRole('button', { name: 'Nuevo usuario' }).click();
    const nuevoUsuario = page.getByRole('form', { name: 'Nuevo usuario' });
    await nuevoUsuario.getByLabel('Usuario', { exact: true }).fill(cocinero.usuario);
    await nuevoUsuario.getByLabel('Contraseña', { exact: true }).fill(cocinero.clave);
    await nuevoUsuario.getByLabel('Rol').selectOption({ label: 'Cocinero' });
    await nuevoUsuario.getByRole('group', { name: 'Sucursales' }).getByLabel('Norte').check();
    await nuevoUsuario.getByRole('button', { name: 'Guardar' }).click();
    await expect(page.getByRole('row', { name: new RegExp(cocinero.usuario) })).toContainText('Norte');

    // En Agotados, con Centro, el administrador pulsa Agotado en el platillo.
    await page.goto(`/r/${slug}/inicio`);
    await page.getByRole('link', { name: 'Agotados' }).first().click();
    await expect(page).toHaveURL(new RegExp(`/r/${slug}/disponibilidad$`));
    await expect(page.getByRole('heading', { level: 1, name: 'Agotados' })).toBeVisible();
    await page.getByLabel('Sucursal').selectOption({ label: 'Centro' });
    await expect(platillo(page, 'Pozole rojo')).toBeVisible();
    await platillo(page, 'Pozole rojo').getByRole('button', { name: 'Agotado' }).click();
    await expect(platillo(page, 'Pozole rojo').getByRole('button', { name: 'Disponible' })).toBeVisible();

    // En Norte, el mismo platillo sigue disponible para el administrador.
    await page.getByLabel('Sucursal').selectOption({ label: 'Norte' });
    await expect(platillo(page, 'Pozole rojo').getByRole('button', { name: 'Agotado' })).toBeVisible();

    // El cocinero, en otro contexto, ve sólo Norte (sin selector) y el platillo disponible.
    const paginaCocinero = await contextoCocinero.newPage();
    await paginaCocinero.goto(`/r/${slug}/login`);
    await paginaCocinero.getByLabel('Usuario', { exact: true }).fill(cocinero.usuario);
    await paginaCocinero.getByLabel('Contraseña', { exact: true }).fill(cocinero.clave);
    await paginaCocinero.getByRole('button', { name: 'Iniciar sesión' }).click();
    await expect(paginaCocinero).toHaveURL(new RegExp(`/r/${slug}/inicio$`));
    await paginaCocinero.getByRole('link', { name: 'Agotados' }).first().click();
    await expect(paginaCocinero).toHaveURL(new RegExp(`/r/${slug}/disponibilidad$`));
    await expect(paginaCocinero.getByRole('heading', { level: 1, name: 'Agotados' })).toBeVisible();
    await expect(paginaCocinero.getByText('Sucursal: Norte')).toBeVisible();
    await expect(paginaCocinero.getByRole('combobox', { name: 'Sucursal' })).toHaveCount(0);
    await expect(platillo(paginaCocinero, 'Pozole rojo').getByRole('button', { name: 'Agotado' })).toBeVisible();
  } finally {
    await contextoCocinero.close();
    await contextoAdmin.close();
  }
});
