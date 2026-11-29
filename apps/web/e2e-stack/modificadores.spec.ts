import { test, expect, type Page } from '@playwright/test';

// Flujo real de la feature 009 contra el sistema levantado con `docker compose up`:
// el administrador general crea un grupo de modificadores, lo vincula a un platillo,
// ve el conteo en el catálogo y no puede eliminarlo mientras esté en uso.

// Fila de la tabla cuya celda Nombre es exactamente `nombre`.
function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

test('009/RF-10: un grupo vinculado a un platillo se ve en el platillo y bloquea su eliminación', async ({ page }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-mod-${marca}`;
  const nombreRestaurante = `Restaurante Modificadores ${marca}`;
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
  await page.getByRole('link', { name: 'Menú' }).first().click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/menu/categorias$`));

  // Crea la categoría Pozoles y su platillo con precio.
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
  await expect(fila(page, 'Pozole rojo')).toBeVisible();

  // Crea el grupo Picoso (mínimo 0, máximo 1) desde Modificadores, en el inicio.
  await page.goto(`/r/${slug}/inicio`);
  await page.getByRole('link', { name: 'Modificadores' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/menu/modificadores$`));
  await expect(page.getByRole('heading', { level: 1, name: 'Grupos de modificadores' })).toBeVisible();
  await page.getByRole('button', { name: 'Nuevo grupo' }).click();
  const nuevoGrupo = page.getByRole('form', { name: 'Nuevo grupo' });
  await nuevoGrupo.getByLabel('Nombre', { exact: true }).fill('Picoso');
  await nuevoGrupo.getByLabel('Mínimo').fill('0');
  await nuevoGrupo.getByLabel('Máximo').fill('1');
  await nuevoGrupo.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nuevo grupo' })).toHaveCount(0);
  await expect(fila(page, 'Picoso')).toContainText('Hasta 1');

  // Desde la fila del platillo, vincula Picoso a todo el platillo.
  await page.goto(`/r/${slug}/menu/categorias`);
  await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
  await fila(page, 'Pozole rojo').getByRole('link', { name: 'Modificadores' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Modificadores de Pozole rojo' })).toBeVisible();
  await page.getByLabel('Aplicar a').selectOption({ label: 'Todo el platillo' });
  await page.getByLabel('Grupo', { exact: true }).selectOption({ label: 'Picoso' });
  await page.getByRole('button', { name: 'Agregar grupo' }).click();

  const todoElPlatillo = page.getByRole('region', { name: 'Todo el platillo', exact: true });
  await expect(todoElPlatillo.getByRole('listitem').filter({ hasText: 'Picoso' })).toBeVisible();

  // En el catálogo, Picoso cuenta 1 platillo.
  await page.goto(`/r/${slug}/menu/modificadores`);
  await expect(fila(page, 'Picoso').getByRole('cell', { name: '1', exact: true })).toBeVisible();

  // Mientras esté en uso no se puede eliminar.
  await fila(page, 'Picoso').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Picoso?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(page.getByRole('alert')).toContainText('El grupo está en uso: desvincúlalo primero o desactívalo');
  await expect(fila(page, 'Picoso')).toBeVisible();
});
