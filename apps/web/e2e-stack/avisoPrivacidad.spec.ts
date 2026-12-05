import { test, expect } from '@playwright/test';

test('014/RF-08: un restaurante nuevo muestra el aviso de ejemplo', async ({ page, browser }) => {
  const adminUsuario = process.env.ADMIN_USERNAME;
  const adminClave = process.env.ADMIN_PASSWORD;
  if (!adminUsuario || !adminClave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }

  const marca = Date.now();
  const slug = `e2e-aviso-${marca}`;
  const nombre = `Restaurante Aviso ${marca}`;
  const usuario = `admin.${marca}`;
  const clave = `Clave-${marca}`;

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

  // Un cliente anónimo (contexto nuevo, sin sesión) abre el directorio y el aviso de ejemplo.
  const contextoPublico = await browser.newContext();
  try {
    const publica = await contextoPublico.newPage();
    await publica.goto(`/r/${slug}`);
    await publica.getByRole('link', { name: 'Aviso de privacidad' }).click();

    await expect(publica).toHaveURL(new RegExp(`/r/${slug}/aviso-de-privacidad$`));
    await expect(publica.getByRole('heading', { level: 1, name: 'Aviso de Privacidad' })).toBeVisible();
    await expect(publica.getByText('Última actualización: 10 de noviembre de 2026')).toBeVisible();
    await expect(
      publica.getByRole('heading', { level: 2, name: 'Datos personales que recabamos' }),
    ).toBeVisible();
  } finally {
    await contextoPublico.close();
  }
});
