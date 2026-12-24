import { test, expect, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';

// Flujo real de la feature 011 contra el sistema levantado con `docker compose up`:
// el administrador general crea un grupo de modificadores sin opciones (incompleto), le agrega
// opciones con y sin costo extra y el grupo pasa a completo en el catálogo.

// Fila de la tabla cuya celda Nombre es exactamente `nombre`.
function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

test('011/RF-14: un grupo pasa de incompleto a completo al agregarle opciones', async ({ page }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-opc-${marca}`;
  const nombreRestaurante = `Restaurante Opciones ${marca}`;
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

  // El administrador entra en su restaurante y abre Modificadores.
  await page.goto(`/r/${slug}/login`);
  await page.getByLabel('Usuario').fill(usuario);
  await page.getByLabel('Contraseña').fill(clave);
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/inicio$`));
  await abrirSeccion(page, 'Modificadores');
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/menu/modificadores$`));
  await expect(page.getByRole('heading', { level: 1, name: 'Grupos de modificadores' })).toBeVisible();

  // Crea Salsas (mínimo 1, máximo 2): sin opciones, queda incompleto.
  await page.getByRole('button', { name: 'Nuevo grupo' }).click();
  const nuevoGrupo = page.getByRole('form', { name: 'Nuevo grupo' });
  await nuevoGrupo.getByLabel('Nombre', { exact: true }).fill('Salsas');
  await nuevoGrupo.getByLabel('Mínimo').fill('1');
  await nuevoGrupo.getByLabel('Máximo').fill('2');
  await nuevoGrupo.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nuevo grupo' })).toHaveCount(0);
  await expect(fila(page, 'Salsas')).toContainText('Incompleto');
  await expect(fila(page, 'Salsas')).toContainText(/0\s*Incompleto/);

  // En Opciones, ve el aviso de grupo incompleto.
  await fila(page, 'Salsas').getByRole('link', { name: 'Opciones' }).click();
  await expect(page.getByRole('heading', { level: 1, name: /Opciones de Salsas/ })).toBeVisible();
  const aviso = page.getByRole('status').filter({ hasText: 'no se muestra a los clientes' });
  await expect(aviso).toContainText(
    'Este grupo pide elegir 1 y sólo tiene 0 opciones activas: no se muestra a los clientes.',
  );

  // Agrega Verde (costo 0, orden 1) y Roja (costo 5, orden 2).
  const opciones = [
    { nombre: 'Verde', costo: '0', orden: '1' },
    { nombre: 'Roja', costo: '5', orden: '2' },
  ];
  for (const o of opciones) {
    await page.getByRole('button', { name: 'Nueva opción' }).click();
    const formulario = page.getByRole('form', { name: 'Nueva opción' });
    await formulario.getByLabel('Nombre', { exact: true }).fill(o.nombre);
    await formulario.getByLabel('Costo extra').fill(o.costo);
    await formulario.getByLabel('Orden').fill(o.orden);
    await formulario.getByRole('button', { name: 'Guardar' }).click();
    await expect(page.getByRole('form', { name: 'Nueva opción' })).toHaveCount(0);
    await expect(fila(page, o.nombre)).toBeVisible();
  }
  await expect(fila(page, 'Verde')).toContainText('Sin costo');
  await expect(fila(page, 'Roja')).toContainText('$5.00');

  // El aviso desaparece.
  await expect(aviso).toHaveCount(0);

  // En el catálogo, Salsas muestra 2 y ya no Incompleto.
  await page.getByRole('link', { name: 'Grupos de modificadores' }).click();
  await expect(page).toHaveURL(new RegExp(`/r/${slug}/menu/modificadores$`));
  await expect(fila(page, 'Salsas')).toBeVisible();
  // La regla ("Elige 1 a 2") también contiene un 2: se comprueba la celda exacta de Opciones.
  await expect(fila(page, 'Salsas').getByRole('cell', { name: '2', exact: true })).toBeVisible();
  await expect(fila(page, 'Salsas')).not.toContainText('Incompleto');
});
