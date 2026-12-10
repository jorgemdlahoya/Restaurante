import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad } from './apiSimulada';
import { aviso, simularAviso } from './apiSimuladaAviso';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import { platilloSimple, simularMenu, type MenuPublicoSimulado } from './apiSimuladaMenu';
import { pedidoRegistrado, simularRegistroPedido, type RespuestaPedidoSimulada } from './apiSimuladaPedidos';
import { consultaDe, pedidoPublico, simularConfirmacion, type PedidoPublicoSimulado } from './apiSimuladaConfirmacion';

// Feature 015: formulario de datos del cliente y envío del pedido desde "Tu pedido".

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursalDirectorio({ nombre: 'Centro', slug: 'centro' });

const AGUA = platilloSimple({ id: 'p-agua', nombre: 'Agua de jamaica', precio: 33.33 });
const TACO = platilloSimple({ id: 'p-taco', nombre: 'Taco de pastor', precio: 45 });
const MENU: MenuPublicoSimulado = { categorias: [{ id: 'c1', nombre: 'Antojitos', platillos: [AGUA, TACO] }] };

const LINEAS = [
  { varianteId: 'v-p-agua', opcionIds: [], cantidad: 2 },
  { varianteId: 'v-p-taco', opcionIds: [], cantidad: 1 },
];

const TEXTO_CONSENTIMIENTO = aviso().textoConsentimiento;
// 016: tras registrar, la página de confirmación avisa del código enviado por WhatsApp.
const AVISO_WHATSAPP = 'Te enviamos un código de 4 dígitos al WhatsApp terminado en 5678';
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Deja el pedido guardado antes de la primera carga, sólo una vez (una recarga ya no lo repone). */
async function precargar(page: Page, lineas: unknown[]) {
  await page.addInitScript(
    ({ clave, texto }) => {
      if (!sessionStorage.getItem('__precargado')) {
        sessionStorage.setItem(clave, texto);
        sessionStorage.setItem('__precargado', '1');
      }
    },
    { clave: 'carrito:la-esquina:centro', texto: JSON.stringify({ v: 2, lineas }) },
  );
}

async function abrir(page: Page, respuestas: RespuestaPedidoSimulada[] = [{ tipo: 'registrado', pedido: pedidoRegistrado() }], lineas: unknown[] = LINEAS) {
  await precargar(page, lineas);
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await simularMenu(page, 'la-esquina', 'centro', MENU);
  await simularAviso(page, 'la-esquina', aviso());
  const api = await simularRegistroPedido(page, 'la-esquina', 'centro', respuestas);
  await simularConfirmacion(page, 'la-esquina', 'centro', 'ped-1', { consulta: [consultaDe(pedidoPublico())] });
  await page.goto('/r/la-esquina/s/centro/pedido');
  await expect(page.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
  return api;
}

const nombre = (page: Page) => page.getByRole('textbox', { name: 'Nombre completo' });
const telefono = (page: Page) => page.getByRole('textbox', { name: 'Número de WhatsApp' });
const casilla = (page: Page) => page.getByRole('checkbox', { name: TEXTO_CONSENTIMIENTO });
const enviar = (page: Page) => page.getByRole('button', { name: /Enviar pedido/ });

async function llenar(page: Page, datos = { nombre: 'José Ñúñez', telefono: '55 1234 5678' }) {
  await nombre(page).fill(datos.nombre);
  await telefono(page).fill(datos.telefono);
  await casilla(page).check();
}

test('015/RF-13: Tu pedido muestra el formulario con la casilla y el aviso en otra pestaña', async ({ page }) => {
  await abrir(page);

  await expect(nombre(page)).toBeVisible();
  await expect(nombre(page)).toHaveAttribute('required', '');
  await expect(telefono(page)).toBeVisible();
  await expect(telefono(page)).toHaveAttribute('required', '');
  await expect(casilla(page)).not.toBeChecked();
  const enlace = page.locator('form').getByRole('link', { name: 'Aviso de Privacidad', exact: true });
  await expect(enlace).toHaveAttribute('href', '/r/la-esquina/aviso-de-privacidad');
  await expect(enlace).toHaveAttribute('target', '_blank');
  await expect(enviar(page)).toBeEnabled();
  await expect(page.getByText('Muy pronto podrás enviar tu pedido desde aquí')).toHaveCount(0);

  const [pestana] = await Promise.all([page.waitForEvent('popup'), enlace.click()]);
  await expect(pestana).toHaveURL(/\/r\/la-esquina\/aviso-de-privacidad$/);
});

test('015/RF-13: sin líneas no hay formulario', async ({ page }) => {
  await abrir(page, undefined, []);

  await expect(page.getByText('Tu pedido está vacío')).toBeVisible();
  await expect(enviar(page)).toHaveCount(0);
  await expect(nombre(page)).toHaveCount(0);
});

test('015/RF-14: el navegador valida nombre, teléfono y casilla sin enviar', async ({ page }) => {
  const api = await abrir(page);

  await nombre(page).fill('Jo');
  await telefono(page).fill('55 1234');
  await enviar(page).click();

  await expect(nombre(page)).toHaveAccessibleDescription('El nombre debe tener al menos 3 caracteres');
  await expect(telefono(page)).toHaveAccessibleDescription('El teléfono debe tener 10 dígitos');
  await expect(casilla(page)).toHaveAccessibleDescription('Debes aceptar el Aviso de Privacidad');

  await nombre(page).fill('Ana 2');
  await enviar(page).click();
  await expect(nombre(page)).toHaveAccessibleDescription(
    'El nombre sólo puede tener letras, espacios, apóstrofo y guion',
  );
  expect(api.peticiones).toHaveLength(0);
});

test('015/RF-14: los 400 del servidor se muestran junto a su campo', async ({ page }) => {
  const api = await abrir(page, [
    {
      tipo: 'validacion',
      errores: {
        nombre: ['El nombre no puede superar 80 caracteres'],
        telefono: ['El teléfono debe tener 10 dígitos'],
      },
    },
  ]);

  await llenar(page);
  await enviar(page).click();

  await expect(nombre(page)).toHaveAccessibleDescription('El nombre no puede superar 80 caracteres');
  await expect(telefono(page)).toHaveAccessibleDescription('El teléfono debe tener 10 dígitos');
  await expect(page.getByRole('row').filter({ hasText: 'Agua de jamaica' })).toBeVisible();
  expect(api.peticiones).toHaveLength(1);
});

test('015/RF-16: al registrar muestra el número, el aviso de WhatsApp y vacía el pedido', async ({ page }) => {
  const api = await abrir(page);

  await llenar(page);
  await enviar(page).click();

  await expect(page.getByText('Pedido #7 registrado')).toBeVisible();
  await expect(page.getByText('$111.66')).toBeVisible();
  await expect(page.getByText(AVISO_WHATSAPP)).toBeVisible();
  await expect(page.getByRole('link', { name: '+52 55 1234 5678' })).toHaveAttribute(
    'href',
    'https://wa.me/525512345678?text=Hola',
  );
  await expect(page.getByRole('row')).toHaveCount(0);
  await expect(enviar(page)).toHaveCount(0);

  expect(api.peticiones).toHaveLength(1);
  const { cuerpo, autorizacion } = api.peticiones[0];
  expect(autorizacion).toBeUndefined();
  expect(cuerpo).toMatchObject({
    nombre: 'José Ñúñez',
    telefono: '55 1234 5678',
    consentimiento: true,
    lineas: [
      { varianteId: 'v-p-agua', opcionIds: [], cantidad: 2, precioUnitario: 33.33 },
      { varianteId: 'v-p-taco', opcionIds: [], cantidad: 1, precioUnitario: 45 },
    ],
  });
  expect(String(cuerpo.claveIdempotencia)).toMatch(UUID);

  expect(await page.evaluate(() => sessionStorage.getItem('carrito:la-esquina:centro'))).toBeNull();
  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro\/pedido\/ped-1\/confirmar$/);
  await page.goto('/r/la-esquina/s/centro/pedido');
  await expect(page.getByText('Tu pedido está vacío')).toBeVisible();
});

test('015/RF-16: un doble clic envía una sola vez y un reintento usa la misma clave', async ({ page }) => {
  const api = await abrir(page, [
    { tipo: 'red' },
    { tipo: 'registrado', pedido: pedidoRegistrado(), retrasoMs: 500 },
  ]);

  await llenar(page);
  await enviar(page).click();
  await expect(page.getByText('No se pudo enviar el pedido. Inténtalo de nuevo.')).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'Agua de jamaica' })).toBeVisible();
  expect(api.peticiones).toHaveLength(1);

  await enviar(page).dblclick();
  await expect(page.getByText('Pedido #7 registrado')).toBeVisible();

  expect(api.peticiones).toHaveLength(2);
  const [primera, segunda] = api.peticiones.map((p) => String(p.cuerpo.claveIdempotencia));
  expect(primera).toMatch(UUID);
  expect(segunda).toBe(primera);
});

// T-08: cambios del pedido (409) y cierre de la sucursal.

async function abrirCon(
  page: Page,
  opciones: {
    sucursal?: typeof CENTRO;
    respuestas: RespuestaPedidoSimulada[];
    lineas?: unknown[];
    consulta?: PedidoPublicoSimulado;
  },
) {
  await precargar(page, opciones.lineas ?? LINEAS);
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [opciones.sucursal ?? CENTRO]);
  const menu = await simularMenu(page, 'la-esquina', 'centro', MENU);
  await simularAviso(page, 'la-esquina', aviso());
  const api = await simularRegistroPedido(page, 'la-esquina', 'centro', opciones.respuestas);
  await simularConfirmacion(page, 'la-esquina', 'centro', 'ped-1', {
    consulta: [consultaDe(opciones.consulta ?? pedidoPublico())],
  });
  await page.goto('/r/la-esquina/s/centro/pedido');
  await expect(page.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
  return { api, menu };
}

const fila = (page: Page, platillo: string) => page.getByRole('row').filter({ hasText: platillo });

test('015/RF-15: un 409 de cambios muestra la lista, actualiza el pedido y el reenvío se registra', async ({ page }) => {
  const { api, menu } = await abrirCon(page, {
    respuestas: [
      {
        tipo: 'cambios',
        cambios: [
          { indice: 0, tipo: 'precio', precioAnterior: 33.33, precioNuevo: 35 },
          { indice: 1, tipo: 'quitada' },
        ],
        total: 70,
      },
      { tipo: 'registrado', pedido: pedidoRegistrado({ numero: 8, total: 70 }) },
    ],
    consulta: pedidoPublico({ numero: 8, total: 70 }),
  });
  // El navegador ya cargó el menú original; después el servidor cambia: el agua sube a $35.00 y el taco ya no se vende.
  await expect(fila(page, 'Taco de pastor')).toBeVisible();
  menu.fijar({
    categorias: [
      {
        id: 'c1',
        nombre: 'Antojitos',
        platillos: [platilloSimple({ id: 'p-agua', nombre: 'Agua de jamaica', precio: 35 })],
      },
    ],
  });

  await llenar(page);
  await enviar(page).click();

  const cambios = page.getByRole('alert').filter({ hasText: 'Tu pedido cambió' });
  await expect(cambios).toBeVisible();
  await expect(cambios).toContainText('Taco de pastor: ya no está disponible');
  await expect(cambios).toContainText('Agua de jamaica: el precio cambió de $33.33 a $35.00');
  await expect(fila(page, 'Taco de pastor')).toHaveCount(0);
  await expect(fila(page, 'Agua de jamaica')).toContainText('$35.00');
  await expect(page.getByRole('paragraph').filter({ hasText: /^Total/ })).toContainText('$70.00');
  const guardado = await page.evaluate(() => sessionStorage.getItem('carrito:la-esquina:centro'));
  expect(JSON.parse(guardado ?? '{}').lineas).toEqual([{ varianteId: 'v-p-agua', opcionIds: [], cantidad: 2 }]);

  await expect(casilla(page)).toBeChecked();
  await enviar(page).click();
  await expect(page.getByText('Pedido #8 registrado')).toBeVisible();

  expect(api.peticiones).toHaveLength(2);
  expect(api.peticiones[1].cuerpo.lineas).toEqual([
    { varianteId: 'v-p-agua', opcionIds: [], cantidad: 2, precioUnitario: 35 },
  ]);
});

test('015/RF-15: si se quitan todas las líneas se explica el cambio', async ({ page }) => {
  await abrirCon(page, {
    lineas: [{ varianteId: 'v-p-taco', opcionIds: [], cantidad: 1 }],
    respuestas: [{ tipo: 'cambios', cambios: [{ indice: 0, tipo: 'quitada' }], total: 0 }],
  });

  await llenar(page);
  await enviar(page).click();

  const cambios = page.getByRole('alert').filter({ hasText: 'Tu pedido cambió' });
  await expect(cambios).toBeVisible();
  await expect(cambios).toContainText('Taco de pastor: ya no está disponible');
  await expect(page.getByText('Tu pedido está vacío')).toBeVisible();
});

// Cerrada dentro de los 30 minutos posteriores al cierre: el directorio indica aceptaPedidos.
const CENTRO_CERRADA = sucursalDirectorio({
  nombre: 'Centro',
  slug: 'centro',
  abierta: false,
  aceptaPedidos: true,
  estado: 'Cerrado · abre mañana a las 09:00',
});

// Cerrada hace horas: fuera del margen, el servidor rechazaría el pedido.
const CENTRO_FUERA_DEL_MARGEN = sucursalDirectorio({
  nombre: 'Centro',
  slug: 'centro',
  abierta: false,
  aceptaPedidos: false,
  estado: 'Cerrado · abre mañana a las 09:00',
});

test('015/RF-17: fuera del margen no se promete terminar el pedido', async ({ page }) => {
  await abrirCon(page, {
    sucursal: CENTRO_FUERA_DEL_MARGEN,
    respuestas: [{ tipo: 'registrado', pedido: pedidoRegistrado() }],
  });

  await expect(page.getByText('Cerrado · abre mañana a las 09:00')).toBeVisible();
  await expect(page.getByText('La sucursal acaba de cerrar; puedes terminar tu pedido')).toHaveCount(0);
});

test('015/RF-17: con la sucursal recién cerrada se puede enviar con aviso', async ({ page }) => {
  const { api } = await abrirCon(page, {
    sucursal: CENTRO_CERRADA,
    respuestas: [{ tipo: 'registrado', pedido: pedidoRegistrado() }],
  });

  await expect(page.getByText('La sucursal acaba de cerrar; puedes terminar tu pedido')).toBeVisible();
  await llenar(page);
  await expect(enviar(page)).toBeEnabled();
  await enviar(page).click();

  await expect(page.getByText('Pedido #7 registrado')).toBeVisible();
  expect(api.peticiones).toHaveLength(1);
});

test('015/RF-17: un 409 de cierre o sin aviso se muestra y no vacía el pedido', async ({ page }) => {
  const { api } = await abrirCon(page, {
    sucursal: CENTRO_FUERA_DEL_MARGEN,
    respuestas: [
      { tipo: 'conflicto', titulo: 'Conflicto', detalle: 'Estamos cerrados, abrimos mañana a las 09:00' },
      { tipo: 'conflicto', titulo: 'Conflicto', detalle: 'Aviso de privacidad no disponible' },
    ],
  });

  await llenar(page);
  await enviar(page).click();
  await expect(
    page.getByRole('alert').filter({ hasText: 'Estamos cerrados, abrimos mañana a las 09:00' }),
  ).toBeVisible();
  await expect(fila(page, 'Agua de jamaica')).toBeVisible();

  await enviar(page).click();
  await expect(page.getByRole('alert').filter({ hasText: 'Aviso de privacidad no disponible' })).toBeVisible();
  await expect(fila(page, 'Taco de pastor')).toBeVisible();
  expect(await page.evaluate(() => sessionStorage.getItem('carrito:la-esquina:centro'))).not.toBeNull();
  expect(api.peticiones).toHaveLength(2);
});
