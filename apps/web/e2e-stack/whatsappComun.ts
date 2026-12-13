import { createHmac } from 'node:crypto';
import { expect, type APIRequestContext, type Page } from '@playwright/test';
import { fila } from './arranquePedido';

// Helpers compartidos por las pruebas de WhatsApp contra el sistema real (features 023 y 024): firma del webhook, lectura
// del buzón simulado y alta de datos de la sucursal. Necesitan la API con WHATSAPP_MODO_PRUEBAS=true y las variables
// WHATSAPP_APP_SECRET y WHATSAPP_VERIFY_TOKEN exportadas (el secreto sólo se lee del entorno, nunca del repositorio).

export const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5000';
const SECRETO = process.env.WHATSAPP_APP_SECRET;

/** Sin ambas variables el webhook responde 404: falla con un mensaje claro (como credencialesAdmin) y no salta en silencio. */
export function exigirVariablesWhatsApp() {
  if (!SECRETO || !process.env.WHATSAPP_VERIFY_TOKEN) {
    throw new Error('Exporta WHATSAPP_APP_SECRET y WHATSAPP_VERIFY_TOKEN (.env)');
  }
}

export interface MensajeBuzon {
  fecha: string;
  tipo: string;
  contenido: Record<string, unknown>;
}

/** Cuerpo de una notificación de Meta con un texto, una selección de lista o un botón de respuesta. */
export function notificacion(
  phoneNumberId: string,
  waId: string,
  id: string,
  entrada: { texto: string } | { seleccion: string } | { boton: string },
): string {
  const base = { from: waId, id, timestamp: String(Math.floor(Date.now() / 1000)) };
  let mensaje: Record<string, unknown>;
  if ('texto' in entrada) {
    mensaje = { ...base, type: 'text', text: { body: entrada.texto } };
  } else if ('seleccion' in entrada) {
    mensaje = {
      ...base,
      type: 'interactive',
      interactive: { type: 'list_reply', list_reply: { id: entrada.seleccion, title: 'Selección' } },
    };
  } else {
    mensaje = {
      ...base,
      type: 'interactive',
      interactive: { type: 'button_reply', button_reply: { id: entrada.boton, title: 'Botón' } },
    };
  }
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
export async function enviarFirmado(request: APIRequestContext, cuerpo: string) {
  const firma = `sha256=${createHmac('sha256', SECRETO!).update(cuerpo, 'utf8').digest('hex')}`;
  const respuesta = await request.post(`${apiUrl}/api/whatsapp/webhook`, {
    headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': firma },
    data: Buffer.from(cuerpo, 'utf8'),
  });
  expect(respuesta.status()).toBe(200);
}

export async function leerBuzon(request: APIRequestContext, waId: string): Promise<MensajeBuzon[]> {
  const respuesta = await request.get(`${apiUrl}/api/pruebas/whatsapp/mensajes`, {
    params: { telefono: `+${waId}` },
  });
  expect(respuesta.status()).toBe(200);
  return (await respuesta.json()) as MensajeBuzon[];
}

/** Sondeo acotado (15 s): espera a que el procesador (cada 2 s) deje en el buzón un mensaje que cumpla `cumple`. */
export async function esperarMensaje(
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
export function filasDeLista(mensaje: MensajeBuzon): { id: string; title: string; description?: string }[] {
  const interactivo = mensaje.contenido.interactive as {
    action: { sections: { rows: { id: string; title: string; description?: string }[] }[] };
  };
  return interactivo.action.sections[0].rows;
}

/** Asigna el `phone_number_id` a la sucursal Centro desde la pantalla de sucursales (edición). */
export async function asignarPhoneNumberId(page: Page, slug: string, phoneNumberId: string) {
  await page.goto(`/r/${slug}/sucursales`);
  await page.getByRole('row', { name: /Centro/ }).getByRole('button', { name: 'Editar' }).click();
  const formulario = page.getByRole('form', { name: 'Editar Centro' });
  await formulario.getByLabel('phone_number_id (opcional)').fill(phoneNumberId);
  await formulario.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Editar Centro' })).toHaveCount(0);
}

export async function agregarVariante(page: Page, nombre: string, precio: string) {
  await page.getByRole('button', { name: 'Nueva variante' }).click();
  const alta = page.getByRole('form', { name: 'Nueva variante' });
  await alta.getByLabel('Nombre', { exact: true }).fill(nombre);
  await alta.getByLabel('Precio').fill(precio);
  await alta.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('form', { name: 'Nueva variante' })).toHaveCount(0);
  await expect(fila(page, nombre)).toBeVisible();
}

export type Entrada = { texto: string } | { seleccion: string } | { boton: string };
export type Predicado = (texto: string, mensaje: MensajeBuzon) => boolean;

export function botonesDe(mensaje: MensajeBuzon): { id: string; title: string }[] {
  const interactivo = mensaje.contenido.interactive as { action: { buttons: { reply: { id: string; title: string } }[] } };
  return interactivo.action.buttons.map((b) => b.reply);
}

export function botonDe(mensaje: MensajeBuzon, titulo: string): { id: string; title: string } {
  const boton = botonesDe(mensaje).find((b) => b.title === titulo);
  expect(boton, `Botón «${titulo}» en ${JSON.stringify(mensaje.contenido)}`).toBeDefined();
  return boton!;
}

export function textoPlano(mensaje: MensajeBuzon): string {
  return (mensaje.contenido.text as { body: string }).body;
}

export function cuerpoDe(mensaje: MensajeBuzon): string {
  return (mensaje.contenido.interactive as { body: { text: string } }).body.text;
}

/**
 * Envía una entrada firmada y espera (sondeo acotado de 15 s) un mensaje NUEVO del bot —posterior a lo que ya había en
 * el buzón— que cumpla `cumple`. Devuelve ese mensaje y todos los nuevos (el bot manda texto y botones por separado).
 */
export function conversacion(request: APIRequestContext, phoneNumberId: string, waId: string, prefijoMensaje: string) {
  let secuencia = 0;
  return async function paso(
    entrada: Entrada,
    descripcion: string,
    cumple: Predicado,
  ): Promise<{ mensaje: MensajeBuzon; nuevos: MensajeBuzon[] }> {
    const previos = (await leerBuzon(request, waId)).length;
    secuencia += 1;
    await enviarFirmado(request, notificacion(phoneNumberId, waId, `${prefijoMensaje}-${secuencia}`, entrada));
    let resultado: { mensaje: MensajeBuzon; nuevos: MensajeBuzon[] } | undefined;
    await expect
      .poll(
        async () => {
          const nuevos = (await leerBuzon(request, waId)).slice(previos);
          const mensaje = nuevos.find((m) => cumple(JSON.stringify(m.contenido), m));
          resultado = mensaje ? { mensaje, nuevos } : undefined;
          return resultado !== undefined;
        },
        { message: `Esperando en el buzón: ${descripcion}`, timeout: 15_000, intervals: [500, 1_000, 1_000] },
      )
      .toBe(true);
    return resultado!;
  };
}

// Identificadores únicos por ejecución: el phone_number_id es único por sucursal y el wa_id (52 + 10 dígitos) por cliente.
export function identificadores() {
  const marca = Date.now();
  return {
    phoneNumberId: String(marca),
    waId: `52${String(marca).slice(-10)}`,
    prefijoMensaje: `wamid.e2e-${marca}`,
  };
}
