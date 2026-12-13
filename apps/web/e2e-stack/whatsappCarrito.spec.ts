import { test, expect, type APIRequestContext } from '@playwright/test';
import { crearCategoria, crearPlatillo, crearRestauranteConSucursalAbierta, fila } from './arranquePedido';
import {
  agregarVariante,
  asignarPhoneNumberId,
  enviarFirmado,
  filasDeLista,
  identificadores,
  leerBuzon,
  notificacion,
  exigirVariablesWhatsApp,
  type MensajeBuzon,
} from './whatsappComun';

// Flujo real de la feature 024 contra el sistema levantado: el cliente elige un platillo por el webhook firmado de
// WhatsApp, lo agrega a su carrito con variante y cantidad, ve el carrito y termina el pedido. El bot responde en el
// buzón simulado (WHATSAPP_MODO_PRUEBAS=true). Los ids de filas y botones se leen del buzón, nunca se construyen.

const TEXTO_CIERRE = 'El cierre de pedidos por WhatsApp estará disponible muy pronto.';

// Sin ambas variables el webhook responde 404: fallar con un mensaje claro y no saltar en silencio.
test.beforeAll(exigirVariablesWhatsApp);

type Entrada = { texto: string } | { seleccion: string } | { boton: string };
type Predicado = (texto: string, mensaje: MensajeBuzon) => boolean;

function botonesDe(mensaje: MensajeBuzon): { id: string; title: string }[] {
  const interactivo = mensaje.contenido.interactive as { action: { buttons: { reply: { id: string; title: string } }[] } };
  return interactivo.action.buttons.map((b) => b.reply);
}

function botonDe(mensaje: MensajeBuzon, titulo: string): { id: string; title: string } {
  const boton = botonesDe(mensaje).find((b) => b.title === titulo);
  expect(boton, `Botón «${titulo}» en ${JSON.stringify(mensaje.contenido)}`).toBeDefined();
  return boton!;
}

function textoPlano(mensaje: MensajeBuzon): string {
  return (mensaje.contenido.text as { body: string }).body;
}

function cuerpoDe(mensaje: MensajeBuzon): string {
  return (mensaje.contenido.interactive as { body: { text: string } }).body.text;
}

/**
 * Envía una entrada firmada y espera (sondeo acotado de 15 s) un mensaje NUEVO del bot —posterior a lo que ya había en
 * el buzón— que cumpla `cumple`. Devuelve ese mensaje y todos los nuevos (el bot manda texto y botones por separado).
 */
function conversacion(request: APIRequestContext, phoneNumberId: string, waId: string, prefijoMensaje: string) {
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

test('024/RF-13: el cliente agrega platillos por WhatsApp y ve su carrito', async ({ page, request }) => {
  test.setTimeout(150_000);
  const { phoneNumberId, waId, prefijoMensaje } = identificadores();
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-wa-carrito');
  await asignarPhoneNumberId(page, slug, phoneNumberId);

  // Menú (restaurante nuevo, nombres únicos): Pozole de dos variantes (Regular 95.00 y Grande 120.00) y Agua de una.
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Platos', '1');
  await fila(page, 'Platos').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');
  await crearPlatillo(page, 'Agua fresca', '30');
  await fila(page, 'Pozole').getByRole('link', { name: 'Variantes' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Variantes de Pozole' })).toBeVisible();
  await agregarVariante(page, 'Grande', '120');

  const paso = conversacion(request, phoneNumberId, waId, prefijoMensaje);

  /** Desde la lista de categorías llega al detalle del platillo y devuelve su botón «Agregar» (id leído del buzón). */
  async function llegarAlDetalle(listaCategorias: MensajeBuzon, platillo: string) {
    const categoria = filasDeLista(listaCategorias).find((f) => f.title === 'Platos');
    expect(categoria?.id).toMatch(/^cat:[0-9a-f]{32}$/);
    const { mensaje: platillos } = await paso(
      { seleccion: categoria!.id },
      'lista de platillos de Platos',
      (texto, m) => m.tipo === 'list' && texto.includes('Platos: elige un platillo.'),
    );
    const elegido = filasDeLista(platillos).find((f) => f.title === platillo);
    expect(elegido?.id).toMatch(/^pla:[0-9a-f]{32}$/);
    const { mensaje: botones } = await paso(
      { seleccion: elegido!.id },
      `botones del detalle de ${platillo}`,
      (texto, m) => m.tipo === 'button' && texto.includes('Agregar') && texto.includes('Ver platillos'),
    );
    expect(botonesDe(botones).map((b) => b.title)).toEqual(['Agregar', 'Ver platillos', 'Ver categorías']);
    const agregar = botonDe(botones, 'Agregar');
    expect(agregar.id).toMatch(/^agr:[0-9a-f]{32}$/);
    return agregar;
  }

  // «Hola»: bienvenida con la lista de categorías.
  const { mensaje: bienvenida } = await paso(
    { texto: 'Hola' },
    'bienvenida con la lista de categorías',
    (texto, m) => m.tipo === 'list' && texto.includes('Bienvenido a') && texto.includes('Platos'),
  );

  // --- Pozole (dos variantes): Agregar → lista de tamaños (RF-03).
  const agregarPozole = await llegarAlDetalle(bienvenida, 'Pozole');
  const { mensaje: tamanos } = await paso(
    { boton: agregarPozole.id },
    'lista de tamaños',
    (texto, m) => m.tipo === 'list' && texto.includes('¿Qué tamaño quieres?'),
  );
  expect(cuerpoDe(tamanos)).toBe('¿Qué tamaño quieres?');
  expect(JSON.stringify(tamanos.contenido)).toContain('Ver tamaños');
  const tamanosFilas = filasDeLista(tamanos);
  expect(tamanosFilas.map((f) => f.title)).toEqual(expect.arrayContaining(['Regular', 'Grande']));
  expect(tamanosFilas.find((f) => f.title === 'Regular')?.description).toBe('$95.00');
  const grande = tamanosFilas.find((f) => f.title === 'Grande');
  expect(grande?.description).toBe('$120.00');
  expect(grande?.id).toMatch(/^var:[0-9a-f]{32}$/);

  // Elegir Grande → pregunta de cantidad con los botones 1, 2 y 3 (RF-04).
  const { mensaje: cantidad } = await paso(
    { seleccion: grande!.id },
    'pregunta de cantidad',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  expect(cuerpoDe(cantidad)).toBe('¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.');
  expect(botonesDe(cantidad).map((b) => b.title)).toEqual(['1', '2', '3']);
  for (const b of botonesDe(cantidad)) expect(b.id).toMatch(new RegExp(`^cant:[0-9a-f]{32}:${b.title}$`));

  // Escribe «2»: se agrega y confirma con el artículo y el total del carrito (RF-10).
  const { mensaje: confirmacion1 } = await paso(
    { texto: '2' },
    'confirmación de 2x Pozole (Grande)',
    (texto, m) => m.tipo === 'button' && texto.includes('2x Pozole (Grande) agregado'),
  );
  expect(cuerpoDe(confirmacion1)).toBe('2x Pozole (Grande) agregado. Tu carrito: 2 artículos · $240.00');
  expect(botonesDe(confirmacion1).map((b) => b.title)).toEqual(['Agregar más', 'Ver carrito', 'Terminar pedido']);

  // --- Agua fresca (una variante): Agregar más → categoría → platillo → Agregar → cantidad directa y botón «1».
  const { mensaje: categorias2 } = await paso(
    { boton: botonDe(confirmacion1, 'Agregar más').id },
    'lista de categorías tras Agregar más',
    (texto, m) => m.tipo === 'list' && texto.includes('Platos'),
  );
  const agregarAgua = await llegarAlDetalle(categorias2, 'Agua fresca');
  const { mensaje: cantidadAgua } = await paso(
    { boton: agregarAgua.id },
    'pregunta de cantidad de Agua fresca (una sola variante, sin lista de tamaños)',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  const unoAgua = botonDe(cantidadAgua, '1');
  expect(unoAgua.id).toMatch(/^cant:[0-9a-f]{32}:1$/);
  const { mensaje: confirmacion2 } = await paso(
    { boton: unoAgua.id },
    'confirmación de 1x Agua fresca',
    (texto, m) => m.tipo === 'button' && texto.includes('1x Agua fresca agregado'),
  );
  expect(cuerpoDe(confirmacion2)).toBe('1x Agua fresca agregado. Tu carrito: 3 artículos · $270.00');

  // --- Pozole Grande otra vez con «1»: se suma a la misma línea (RF-07).
  const { mensaje: categorias3 } = await paso(
    { boton: botonDe(confirmacion2, 'Agregar más').id },
    'lista de categorías tras Agregar más (2.ª vez)',
    (texto, m) => m.tipo === 'list' && texto.includes('Platos'),
  );
  const agregarPozole2 = await llegarAlDetalle(categorias3, 'Pozole');
  const { mensaje: tamanos2 } = await paso(
    { boton: agregarPozole2.id },
    'lista de tamaños (2.ª vez)',
    (texto, m) => m.tipo === 'list' && texto.includes('¿Qué tamaño quieres?'),
  );
  const grande2 = filasDeLista(tamanos2).find((f) => f.title === 'Grande');
  expect(grande2, 'Fila «Grande» en la lista de tamaños (2.ª vez)').toBeDefined();
  const { mensaje: cantidad2 } = await paso(
    { seleccion: grande2!.id },
    'pregunta de cantidad (2.ª vez)',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  const { mensaje: confirmacion3 } = await paso(
    { boton: botonDe(cantidad2, '1').id },
    'confirmación de 1x Pozole (Grande)',
    (texto, m) => m.tipo === 'button' && texto.includes('1x Pozole (Grande) agregado'),
  );
  expect(cuerpoDe(confirmacion3)).toBe('1x Pozole (Grande) agregado. Tu carrito: 4 artículos · $390.00');

  // --- Ver carrito: Pozole (Grande) suma 3 y el total es $390.00 (RF-13).
  const { mensaje: carritoBotones, nuevos: carrito } = await paso(
    { boton: botonDe(confirmacion3, 'Ver carrito').id },
    'botones tras el resumen del carrito',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Qué quieres hacer?'),
  );
  const resumen = carrito.find((m) => m.tipo === 'text');
  expect(resumen, 'Mensaje de texto con el resumen del carrito').toBeDefined();
  const textoResumen = textoPlano(resumen!);
  expect(textoResumen).toContain('🛒 Tu carrito:');
  expect(textoResumen).toContain('3x Pozole (Grande) · $360.00');
  expect(textoResumen).toContain('1x Agua fresca · $30.00');
  expect(textoResumen).toContain('Total: $390.00');
  expect(botonesDe(carritoBotones).map((b) => b.title)).toEqual(['Agregar más', 'Terminar pedido']);

  // --- Terminar pedido: el mismo resumen y el aviso de cierre próximo (RF-15).
  const { mensaje: botonesCierre, nuevos: cierre } = await paso(
    { boton: botonDe(carritoBotones, 'Terminar pedido').id },
    'botones tras terminar el pedido',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Qué quieres hacer?'),
  );
  expect(botonesDe(botonesCierre).map((b) => b.title)).toEqual(['Agregar más', 'Ver carrito']);
  const mensajeCierre = cierre.find((m) => m.tipo === 'text');
  expect(mensajeCierre, 'Mensaje de texto con el resumen al terminar').toBeDefined();
  const textoCierre = textoPlano(mensajeCierre!);
  expect(textoCierre).toContain('3x Pozole (Grande) · $360.00');
  expect(textoCierre).toContain('Total: $390.00');
  expect(textoCierre).toContain(TEXTO_CIERRE);
});
