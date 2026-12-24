import { expect, type Page } from '@playwright/test';
import { abrirSeccion } from './navegacion';

// Arranque compartido por las pruebas de pedido web contra el sistema levantado (015, 016): la plataforma crea un
// restaurante con su administrador, éste crea la sucursal `Centro` abierta y el cliente registra un pedido.

const DIAS = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'];

export const TEXTO_CONSENTIMIENTO =
  'Acepto el Aviso de Privacidad y autorizo recibir por WhatsApp mensajes relacionados con mi pedido (código de confirmación y aviso de orden lista).';

/** Credenciales del administrador de plataforma, tomadas de `.env`. */
export function credencialesAdmin() {
  const usuario = process.env.ADMIN_USERNAME;
  const clave = process.env.ADMIN_PASSWORD;
  if (!usuario || !clave) {
    throw new Error('Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)');
  }
  return { usuario, clave };
}

// Fila de la tabla cuya celda Nombre es exactamente `nombre`.
export function fila(page: Page, nombre: string) {
  return page.getByRole('row').filter({ has: page.getByRole('cell', { name: nombre, exact: true }) });
}

export async function crearCategoria(page: Page, nombre: string, orden: string) {
  await page.getByRole('button', { name: 'Nueva categoría' }).click();
  const formulario = page.getByRole('form', { name: 'Nueva categoría' });
  await formulario.getByLabel('Nombre', { exact: true }).fill(nombre);
  await formulario.getByLabel('Orden').fill(orden);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(fila(page, nombre)).toBeVisible();
}

export async function crearPlatillo(page: Page, nombre: string, precio: string) {
  await page.getByRole('button', { name: 'Nuevo platillo' }).click();
  const formulario = page.getByRole('form', { name: 'Nuevo platillo' });
  await formulario.getByLabel('Nombre', { exact: true }).fill(nombre);
  await formulario.getByLabel('Orden').fill('1');
  await formulario.getByLabel('Precio').fill(precio);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nuevo platillo' })).toHaveCount(0);
}

/**
 * La plataforma crea el restaurante `<prefijo>-<marca>` con su administrador; éste entra y crea la sucursal
 * `Centro` (slug `centro`) abierta en este momento. Deja la sesión del administrador abierta en `page`.
 */
export async function crearRestauranteConSucursalAbierta(page: Page, prefijo: string) {
  const admin = credencialesAdmin();
  const marca = Date.now();
  const slug = `${prefijo}-${marca}`;
  const nombreRestaurante = `Restaurante ${prefijo} ${marca}`;
  const usuario = `admin.${marca}`;
  const clave = `Clave-${marca}`;
  // El WhatsApp es único en toda la plataforma: +52 y 10 dígitos derivados de la marca de tiempo.
  const whatsApp = `+52${String(marca).slice(-10)}`;

  await page.goto('/plataforma/login');
  await page.getByLabel('Usuario').fill(admin.usuario);
  await page.getByLabel('Contraseña').fill(admin.clave);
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

  return { slug };
}

/** En `Tu pedido`, el cliente escribe sus datos, acepta el aviso y envía el pedido. */
export async function enviarPedido(cliente: Page, nombre: string, whatsApp: string) {
  await cliente.getByRole('textbox', { name: 'Nombre completo' }).fill(nombre);
  await cliente.getByRole('textbox', { name: 'Número de WhatsApp' }).fill(whatsApp);
  await cliente.getByRole('checkbox', { name: TEXTO_CONSENTIMIENTO }).check();
  await cliente.getByRole('button', { name: 'Enviar pedido' }).click();
}

const AVISO_MODO_PRUEBAS = /Modo de pruebas: tu código es (\d{4})/;

/**
 * En la página `Pedido #N registrado`, el cliente lee el código que el modo de pruebas muestra (necesita
 * WHATSAPP_MODO_PRUEBAS=true en la API), lo escribe y confirma el pedido.
 */
export async function confirmarPedidoConCodigo(cliente: Page, numero: number) {
  const aviso = cliente.getByText(AVISO_MODO_PRUEBAS);
  if ((await aviso.count()) === 0) {
    throw new Error('Activa WHATSAPP_MODO_PRUEBAS=true en la API');
  }
  const codigo = AVISO_MODO_PRUEBAS.exec((await aviso.textContent()) ?? '')![1];
  await cliente.getByRole('textbox', { name: 'Código', exact: true }).fill(codigo);
  // Instante de la confirmación: se toma justo antes de pulsar, para medir RNF-01 desde ahí.
  const inicio = Date.now();
  await cliente.getByRole('button', { name: 'Confirmar pedido' }).click();
  await expect(cliente.getByRole('heading', { level: 1, name: `¡Pedido #${numero} confirmado!` })).toBeVisible();
  return inicio;
}
