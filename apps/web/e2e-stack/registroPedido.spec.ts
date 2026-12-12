import { test, expect, type Page } from '@playwright/test';
import { crearCategoria, crearPlatillo, crearRestauranteConSucursalAbierta, enviarPedido, fila } from './arranquePedido';

// Flujo real de la feature 015 contra el sistema levantado con `docker compose up` (con el aviso de ejemplo
// montado en AVISOS_PRIVACIDAD_DIR): el cliente registra su pedido y recibe su número.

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

test('015/RF-16: el cliente registra su pedido y recibe su número', async ({ page, browser }) => {
  // Arma el menú completo y dos clientes por la interfaz: en el servidor rebasa los 30 s por defecto.
  test.setTimeout(90_000);
  // La plataforma crea el restaurante y su administrador crea la sucursal Centro, abierta.
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-ped');

  // Menú: Agua de jamaica (simple, 33.33) y Pozole configurable (Chico 95.00 / Grande 120.00, Salsa, Extras).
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
  await fila(page, 'Regular').getByRole('button', { name: 'Eliminar' }).click();
  await page.getByRole('dialog', { name: '¿Eliminar Regular?' }).getByRole('button', { name: 'Eliminar' }).click();
  await expect(fila(page, 'Regular')).toHaveCount(0);

  await crearGrupo(page, slug, 'Salsa', '1', '1', [
    { nombre: 'Verde', costo: '0' },
    { nombre: 'Roja', costo: '0' },
  ]);
  await crearGrupo(page, slug, 'Extras', '0', '2', [{ nombre: 'Queso', costo: '10' }]);

  await page.goto(`/r/${slug}/menu/categorias`);
  await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
  await fila(page, 'Pozole').getByRole('link', { name: 'Modificadores' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Modificadores de Pozole' })).toBeVisible();
  await vincularGrupo(page, 'Todo el platillo', 'Salsa');
  await vincularGrupo(page, 'Grande', 'Extras');

  // El cliente (contexto nuevo, sin sesión) agrega un platillo simple y uno configurable y abre "Tu pedido".
  const contextoUno = await browser.newContext();
  const contextoDos = await browser.newContext();
  try {
    const cliente = await contextoUno.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await expect(cliente.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();

    await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();

    await cliente.getByRole('article', { name: 'Pozole' }).getByRole('button', { name: 'Elegir Pozole' }).click();
    const panel = cliente.getByRole('dialog', { name: 'Pozole' });
    await expect(panel).toBeVisible();
    await panel.getByRole('radio', { name: /Grande/ }).check();
    await panel.getByRole('group', { name: /Salsa/ }).getByRole('radio', { name: /Roja/ }).check();
    await panel.getByRole('group', { name: /Extras/ }).getByRole('checkbox', { name: /Queso/ }).check();
    await panel.getByRole('button', { name: 'Agregar al pedido' }).click();
    await expect(cliente.getByRole('dialog')).toHaveCount(0);
    await expect(cliente.getByText('2 artículos')).toBeVisible();

    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente).toHaveURL(new RegExp(`/r/${slug}/s/centro/pedido$`));
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();

    await enviarPedido(cliente, 'José Ñúñez', '55 1234 5678');

    // 016: tras registrar, la pantalla de confirmación muestra el número y pide el código de WhatsApp.
    await expect(cliente).toHaveURL(new RegExp(`/r/${slug}/s/centro/pedido/[^/]+/confirmar$`));
    await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();

    // Un segundo cliente, desde otra pestaña con su propio carrito, recibe el número siguiente.
    const otro = await contextoDos.newPage();
    await otro.goto(`/r/${slug}/s/centro`);
    await expect(otro.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();
    await otro.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    await otro.getByRole('button', { name: 'Continuar' }).click();
    await expect(otro.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    await enviarPedido(otro, 'María Pérez', '5598765432');

    await expect(otro.getByRole('heading', { level: 1, name: 'Pedido #2 registrado' })).toBeVisible();
  } finally {
    await contextoUno.close();
    await contextoDos.close();
  }
});
