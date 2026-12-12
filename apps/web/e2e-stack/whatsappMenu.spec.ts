import { createHmac } from 'node:crypto';
import { test, expect, type APIRequestContext, type Browser, type Page } from '@playwright/test';
import {
  confirmarPedidoConCodigo,
  crearCategoria,
  crearPlatillo,
  crearRestauranteConSucursalAbierta,
  enviarPedido,
  fila,
} from './arranquePedido';

// Flujo real de la feature 023 contra el sistema levantado: el cliente escribe a la sucursal por el webhook firmado
// de WhatsApp y el bot responde en el buzón simulado. Necesita la API con WHATSAPP_MODO_PRUEBAS=true y las variables
// WHATSAPP_APP_SECRET y WHATSAPP_VERIFY_TOKEN exportadas (el secreto sólo se lee del entorno, nunca del repositorio).

const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5000';
const SECRETO = process.env.WHATSAPP_APP_SECRET;
const ETIQUETA_VOCEAR = '⚠ No se pudo avisar por WhatsApp — vocear al cliente';
const TEXTO_BAJA = 'Listo, ya no te enviaremos avisos de esta sucursal.';

// Sin ambas variables el webhook responde 404: fallar con un mensaje claro (como credencialesAdmin) y no saltar en silencio.
test.beforeAll(() => {
  if (!SECRETO || !process.env.WHATSAPP_VERIFY_TOKEN) {
    throw new Error('Exporta WHATSAPP_APP_SECRET y WHATSAPP_VERIFY_TOKEN (.env)');
  }
});

interface MensajeBuzon {
  fecha: string;
  tipo: string;
  contenido: Record<string, unknown>;
}

/** Cuerpo de una notificación de Meta con un mensaje de texto o una selección interactiva. */
function notificacion(
  phoneNumberId: string,
  waId: string,
  id: string,
  entrada: { texto: string } | { seleccion: string },
): string {
  const base = { from: waId, id, timestamp: String(Math.floor(Date.now() / 1000)) };
  const mensaje =
    'texto' in entrada
      ? { ...base, type: 'text', text: { body: entrada.texto } }
      : {
          ...base,
          type: 'interactive',
          interactive: { type: 'list_reply', list_reply: { id: entrada.seleccion, title: 'Selección' } },
        };
  return JSON.stringify({
    object: 'whatsapp_business_account',
    entry: [
      {
        id: 'WABA-E2E',
        changes: [
          {
            field: 'messages',
            value: {
              messaging_product: 'whatsapp',
              metadata: { display_phone_number: '15550001111', phone_number_id: phoneNumberId },
              contacts: [{ profile: { name: 'Cliente E2E' }, wa_id: waId }],
              messages: [mensaje],
            },
          },
        ],
      },
    ],
  });
}

/** Firma los bytes exactos del cuerpo con HMAC-SHA256 y lo envía al webhook. */
async function enviarFirmado(request: APIRequestContext, cuerpo: string) {
  const firma = `sha256=${createHmac('sha256', SECRETO!).update(cuerpo, 'utf8').digest('hex')}`;
  const respuesta = await request.post(`${apiUrl}/api/whatsapp/webhook`, {
    headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': firma },
    data: Buffer.from(cuerpo, 'utf8'),
  });
  expect(respuesta.status()).toBe(200);
}

async function leerBuzon(request: APIRequestContext, waId: string): Promise<MensajeBuzon[]> {
  const respuesta = await request.get(`${apiUrl}/api/pruebas/whatsapp/mensajes`, {
    params: { telefono: `+${waId}` },
  });
  expect(respuesta.status()).toBe(200);
  return (await respuesta.json()) as MensajeBuzon[];
}

/** Sondeo acotado (15 s): espera a que el procesador (cada 2 s) deje en el buzón un mensaje que cumpla `cumple`. */
async function esperarMensaje(
  request: APIRequestContext,
  waId: string,
  descripcion: string,
  cumple: (texto: string, mensaje: MensajeBuzon) => boolean,
): Promise<MensajeBuzon> {
  let encontrado: MensajeBuzon | undefined;
  await expect
    .poll(
      async () => {
        const mensajes = await leerBuzon(request, waId);
        encontrado = mensajes.find((m) => cumple(JSON.stringify(m.contenido), m));
        return encontrado !== undefined;
      },
      { message: `Esperando en el buzón: ${descripcion}`, timeout: 15_000, intervals: [500, 1_000, 1_000] },
    )
    .toBe(true);
  return encontrado!;
}

/** Ids de las filas de la primera sección de una lista interactiva. */
function filasDeLista(mensaje: MensajeBuzon): { id: string; title: string; description?: string }[] {
  const interactivo = mensaje.contenido.interactive as {
    action: { sections: { rows: { id: string; title: string; description?: string }[] }[] };
  };
  return interactivo.action.sections[0].rows;
}

/** Asigna el `phone_number_id` a la sucursal Centro desde la pantalla de sucursales (edición). */
async function asignarPhoneNumberId(page: Page, slug: string, phoneNumberId: string) {
  await page.goto(`/r/${slug}/sucursales`);
  await page.getByRole('row', { name: /Centro/ }).getByRole('button', { name: 'Editar' }).click();
  const formulario = page.getByRole('form', { name: 'Editar Centro' });
  await formulario.getByLabel('phone_number_id (opcional)').fill(phoneNumberId);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Editar Centro' })).toHaveCount(0);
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

// Identificadores únicos por ejecución: el phone_number_id es único por sucursal y el wa_id (52 + 10 dígitos) por cliente.
function identificadores() {
  const marca = Date.now();
  return {
    phoneNumberId: String(marca),
    waId: `52${String(marca).slice(-10)}`,
    prefijoMensaje: `wamid.e2e-${marca}`,
  };
}

test('023/RF-09: el cliente saluda por WhatsApp y recorre el menú', async ({ page, request }) => {
  test.setTimeout(90_000);
  const { phoneNumberId, waId, prefijoMensaje } = identificadores();

  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-wa');
  await asignarPhoneNumberId(page, slug, phoneNumberId);

  // Menú: categoría Pozoles con el platillo Pozole de dos variantes (Regular 95.00 y Grande 120.00).
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Pozoles', '1');
  await fila(page, 'Pozoles').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');
  await fila(page, 'Pozole').getByRole('link', { name: 'Variantes' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Variantes de Pozole' })).toBeVisible();
  await agregarVariante(page, 'Grande', '120');

  // «Hola» firmado: bienvenida con el aviso de privacidad y la lista con la categoría.
  await enviarFirmado(request, notificacion(phoneNumberId, waId, `${prefijoMensaje}-1`, { texto: 'Hola' }));
  const bienvenida = await esperarMensaje(
    request,
    waId,
    'bienvenida con la lista de categorías',
    (texto, m) => m.tipo === 'list' && texto.includes('Bienvenido a') && texto.includes('Pozoles'),
  );
  expect(JSON.stringify(bienvenida.contenido)).toContain(`/r/${slug}/aviso-de-privacidad`);
  const categoria = filasDeLista(bienvenida).find((f) => f.title === 'Pozoles');
  expect(categoria?.id).toMatch(/^cat:[0-9a-f]{32}$/);

  // Elige la categoría: lista con el platillo y su precio «Desde».
  await enviarFirmado(request, notificacion(phoneNumberId, waId, `${prefijoMensaje}-2`, { seleccion: categoria!.id }));
  const platillos = await esperarMensaje(
    request,
    waId,
    'lista de platillos de Pozoles',
    (texto, m) => m.tipo === 'list' && texto.includes('Pozoles: elige un platillo.'),
  );
  const platillo = filasDeLista(platillos).find((f) => f.title === 'Pozole');
  expect(platillo?.id).toMatch(/^pla:[0-9a-f]{32}$/);
  expect(platillo?.description).toContain('Desde $95.00');

  // Elige el platillo: detalle con una línea por variante y los botones.
  await enviarFirmado(request, notificacion(phoneNumberId, waId, `${prefijoMensaje}-3`, { seleccion: platillo!.id }));
  // El bot manda dos mensajes: el texto del detalle y, después, los botones.
  const detalle = await esperarMensaje(
    request,
    waId,
    'texto del detalle del platillo',
    (texto, m) => m.tipo === 'text' && texto.includes('*Pozole*'),
  );
  const textoDetalle = JSON.stringify(detalle.contenido);
  expect(textoDetalle).toContain('Regular: $95.00');
  expect(textoDetalle).toContain('Grande: $120.00');
  const botones = await esperarMensaje(
    request,
    waId,
    'botones del detalle',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Qué quieres hacer?'),
  );
  const textoBotones = JSON.stringify(botones.contenido);
  expect(textoBotones).toContain('Ver platillos');
  expect(textoBotones).toContain('Ver categorías');
  expect(new Date(botones.fecha).getTime()).toBeGreaterThanOrEqual(new Date(detalle.fecha).getTime());
});

/** Deja el pedido #1 del teléfono confirmado, con Cocina y Caja abiertas con la misma sesión del administrador. */
async function prepararPedidoConfirmado(page: Page, browser: Browser, slug: string, telefonoCliente: string) {
  await page.goto(`/r/${slug}/tablero/cocina`);
  await expect(page.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();
  await expect(page.getByText('No hay pedidos por preparar')).toBeVisible();
  const cocina = page;
  // La sesión vive en sessionStorage (por pestaña): se copia a la segunda página antes de que cargue.
  const sesion = await cocina.evaluate(() => JSON.stringify(Object.entries(sessionStorage)));
  const caja = await cocina.context().newPage();
  await caja.addInitScript((volcado) => {
    for (const [clave, valor] of JSON.parse(volcado) as [string, string][]) {
      if (!clave.startsWith('tablero.')) sessionStorage.setItem(clave, valor);
    }
  }, sesion);
  await caja.goto(`/r/${slug}/tablero/caja`);
  await expect(caja.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  await expect(caja.getByText('No hay pedidos activos')).toBeVisible();
  // Con SignalR conectado (sin el aviso de reconexión) la tarjeta del pedido llega sin recargar.
  for (const tablero of [cocina, caja]) {
    await expect(tablero.getByRole('button', { name: 'Activar sonido' })).toBeVisible();
    await expect(tablero.getByText('Sin conexión en tiempo real. Reconectando…')).toHaveCount(0);
  }

  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    await enviarPedido(cliente, 'José Ñúñez', telefonoCliente);
    await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();
    await confirmarPedidoConCodigo(cliente, 1);
  } finally {
    await contexto.close();
  }
  return { cocina, caja };
}

test('023/RF-21: tras BAJA, marcar el pedido como listo hace que Caja vea "vocea al cliente"', async ({
  page,
  browser,
  request,
}) => {
  test.setTimeout(90_000);
  const { phoneNumberId, prefijoMensaje } = identificadores();
  // El mismo teléfono registra el pedido web y escribe BAJA: 10 dígitos distintos de otras pruebas.
  const diezDigitos = `55${String(Date.now()).slice(-8)}`;
  const waId = `52${diezDigitos}`;

  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-wa-baja');
  await asignarPhoneNumberId(page, slug, phoneNumberId);
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Bebidas', '1');
  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Agua de jamaica', '33.33');

  const { cocina, caja } = await prepararPedidoConfirmado(page, browser, slug, diezDigitos);
  const tarjetaCocina = cocina.getByRole('article', { name: 'Pedido #1', exact: true });
  const tarjetaCaja = caja.getByRole('article', { name: 'Pedido #1', exact: true });
  await expect(tarjetaCocina).toBeVisible({ timeout: 10_000 });
  await expect(tarjetaCaja).toBeVisible({ timeout: 10_000 });

  // El cliente escribe BAJA: el bot confirma la baja de avisos en el buzón.
  await enviarFirmado(request, notificacion(phoneNumberId, waId, `${prefijoMensaje}-baja`, { texto: 'BAJA' }));
  await esperarMensaje(request, waId, 'la confirmación de la baja de avisos', (texto) => texto.includes(TEXTO_BAJA));

  // Cocina lleva el pedido a lista: sin avisos permitidos, Caja pide vocear al cliente.
  await tarjetaCocina.getByRole('button', { name: 'Iniciar preparación' }).click();
  await expect(tarjetaCaja).toContainText('En preparación');
  await tarjetaCocina.getByRole('button', { name: 'Lista' }).click();
  await expect(tarjetaCaja).toContainText('Lista para entregar');
  await expect(tarjetaCaja.getByText(ETIQUETA_VOCEAR)).toBeVisible();
});
