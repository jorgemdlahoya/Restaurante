import { test, expect } from '@playwright/test';
import { crearCategoria, crearPlatillo, crearRestauranteConSucursalAbierta, fila } from './arranquePedido';
import {
  asignarPhoneNumberId,
  botonDe,
  botonesDe,
  conversacion,
  cuerpoDe,
  exigirVariablesWhatsApp,
  filasDeLista,
  identificadores,
  textoPlano,
} from './whatsappComun';

// Flujo real de la feature 025 contra el sistema levantado: el cliente arma su carrito por el webhook firmado de
// WhatsApp, toca «Terminar pedido», escribe su nombre, ve el resumen final, confirma y recibe su ticket; el pedido
// llega confirmado al tablero de Caja con el canal «WhatsApp». El bot responde en el buzón simulado
// (WHATSAPP_MODO_PRUEBAS=true). Los ids de filas y botones se leen del buzón, nunca se construyen. El teléfono del
// cliente es único por ejecución, así que el nombre recordado y el límite por hora no dependen de otras corridas.

// Sin ambas variables el webhook responde 404: fallar con un mensaje claro y no saltar en silencio.
test.beforeAll(exigirVariablesWhatsApp);

test('025/RF-07: el cliente cierra su pedido por WhatsApp y llega a Caja', async ({ page, request }) => {
  test.setTimeout(150_000);
  const { phoneNumberId, waId, prefijoMensaje } = identificadores();
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-wa-cierre');
  await asignarPhoneNumberId(page, slug, phoneNumberId);

  // Menú (restaurante nuevo, nombres únicos): un platillo de una sola variante.
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Platos', '1');
  await fila(page, 'Platos').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');

  const paso = conversacion(request, phoneNumberId, waId, prefijoMensaje);

  // --- Carrito con un platillo: Hola → categoría → platillo → Agregar → cantidad «2».
  const { mensaje: bienvenida } = await paso(
    { texto: 'Hola' },
    'bienvenida con la lista de categorías',
    (texto, m) => m.tipo === 'list' && texto.includes('Bienvenido a') && texto.includes('Platos'),
  );
  const categoria = filasDeLista(bienvenida).find((f) => f.title === 'Platos');
  expect(categoria?.id).toMatch(/^cat:[0-9a-f]{32}$/);
  const { mensaje: platillos } = await paso(
    { seleccion: categoria!.id },
    'lista de platillos de Platos',
    (texto, m) => m.tipo === 'list' && texto.includes('Platos: elige un platillo.'),
  );
  const pozole = filasDeLista(platillos).find((f) => f.title === 'Pozole');
  expect(pozole?.id).toMatch(/^pla:[0-9a-f]{32}$/);
  const { mensaje: detalle } = await paso(
    { seleccion: pozole!.id },
    'botones del detalle de Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('Agregar') && texto.includes('Ver platillos'),
  );
  const { mensaje: cantidad } = await paso(
    { boton: botonDe(detalle, 'Agregar').id },
    'pregunta de cantidad de Pozole (una sola variante, sin lista de tamaños)',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  const { mensaje: agregado } = await paso(
    { boton: botonDe(cantidad, '2').id },
    'confirmación de 2x Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('2x Pozole agregado'),
  );
  expect(cuerpoDe(agregado)).toBe('2x Pozole agregado. Tu carrito: 2 artículos · $190.00');

  // --- Terminar pedido: un teléfono nuevo no tiene nombre recordado, así que la petición llega como texto sin botones.
  const { mensaje: peticion } = await paso(
    { boton: botonDe(agregado, 'Terminar pedido').id },
    'petición del nombre',
    (texto, m) => m.tipo === 'text' && texto.includes('Para identificar tu pedido al recogerlo, por favor escribe tu nombre.'),
  );
  expect(textoPlano(peticion)).toBe('Para identificar tu pedido al recogerlo, por favor escribe tu nombre.');

  // --- El cliente escribe su nombre: resumen final (RF-05) y botones «Confirmar pedido» · «Agregar más».
  const { mensaje: botonesResumen, nuevos: resumenFinal } = await paso(
    { texto: 'Ana López' },
    'botones del resumen final',
    (texto, m) => m.tipo === 'button' && texto.includes('Confirmar pedido'),
  );
  const resumen = resumenFinal.find((m) => m.tipo === 'text');
  expect(resumen, 'Mensaje de texto con el resumen final').toBeDefined();
  const textoResumen = textoPlano(resumen!);
  expect(textoResumen).toContain('🧾 Tu pedido en ');
  expect(textoResumen).toContain('2x Pozole · $190.00');
  expect(textoResumen).toContain('Total: $190.00');
  expect(textoResumen).toContain('IVA incluido: $');
  expect(textoResumen).toContain('Pago al recoger en caja.');
  expect(textoResumen).toContain('A nombre de: Ana López');
  expect(textoResumen).toMatch(/Al confirmar aceptas nuestro Aviso de Privacidad: https?:\/\/\S+/);
  expect(cuerpoDe(botonesResumen)).toBe('¿Qué quieres hacer?');
  expect(botonesDe(botonesResumen).map((b) => b.title)).toEqual(['Confirmar pedido', 'Agregar más', 'Editar carrito']);
  expect(botonDe(botonesResumen, 'Confirmar pedido').id).toMatch(/^confirmar:[0-9a-f]{32}:[1-9][0-9]*$/);

  // --- Confirmar pedido: ticket con el número (RF-08).
  const { mensaje: ticket } = await paso(
    { boton: botonDe(botonesResumen, 'Confirmar pedido').id },
    'ticket del pedido confirmado',
    (texto, m) => m.tipo === 'text' && texto.includes('✅ Pedido #'),
  );
  const textoTicket = textoPlano(ticket);
  const numero = /✅ Pedido #(\d+) confirmado/.exec(textoTicket)?.[1];
  expect(numero, `Número de pedido en el ticket: ${textoTicket}`).toBeDefined();
  expect(textoTicket).toContain('A nombre de: Ana López');
  expect(textoTicket).toContain('2x Pozole · $190.00');
  expect(textoTicket).toContain('Total: $190.00');
  expect(textoTicket).toContain('Pago al recoger en caja.');
  expect(textoTicket).toContain('Te avisaremos por aquí cuando esté listo para recoger.');

  // --- Caja (con la sesión del administrador de este navegador) muestra el pedido confirmado con la etiqueta «WhatsApp»
  // (RF-18).
  await page.goto(`/r/${slug}/tablero/caja`);
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  const tarjeta = page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
  await expect(tarjeta).toBeVisible({ timeout: 10_000 });
  await expect(tarjeta).toContainText('WhatsApp');
  await expect(tarjeta).toContainText('Ana López');
  await expect(tarjeta).toContainText('Nuevo');
  await expect(tarjeta).toContainText('Por cobrar');
});
