import { expect, type Locator, type Page } from '@playwright/test';

// Navegación del portal del restaurante con el menú lateral (feature 032).

/** Pulsa «Abrir menú» y devuelve el panel abierto. */
export async function abrirMenu(page: Page): Promise<Locator> {
  await page.getByRole('button', { name: 'Abrir menú' }).click();
  const menu = page.getByRole('dialog', { name: 'Menú' });
  await expect(menu).toBeVisible();
  return menu;
}

/** Abre el menú lateral y elige la sección `nombre`. */
export async function abrirSeccion(page: Page, nombre: string): Promise<void> {
  const menu = await abrirMenu(page);
  await menu.getByRole('link', { name: nombre, exact: true }).click();
  await expect(menu).toBeHidden();
}
