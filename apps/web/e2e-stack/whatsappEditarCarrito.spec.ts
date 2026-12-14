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

// Flujo real de la feature 027 contra el sistema levantado: el cliente arma su carrito con dos platillos por el webhook
// firmado de WhatsApp, toca «Editar carrito», cambia la cantidad de uno escribiendo un número y quita el otro, termina,
// da su nombre y confirma; el pedido llega a Caja con la cantidad editada. El bot responde en el buzón simulado
// (WHATSAPP_MODO_PRUEBAS=true). Los ids de filas y botones se leen del buzón, nunca se construyen. El teléfono del
// cliente es único por ejecución.

// Sin ambas variables el webhook responde 404: fallar con un mensaje claro y no saltar en silencio.
test.beforeAll(exigirVariablesWhatsApp);

test('027/RF-08: el cliente edita su carrito por WhatsApp y confirma', async ({ page, request }) => {
  test.setTimeout(150_000);
  const { phoneNumberId, waId, prefijoMensaje } = identificadores();
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-wa-edit');
  await asignarPhoneNumberId(page, slug, phoneNumberId);

  // Menú (restaurante nuevo): dos platillos de una sola variante en la misma categoría.
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Platos', '1');
  await fila(page, 'Platos').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');
  await crearPlatillo(page, 'Tacos', '40');

  const paso = conversacion(request, phoneNumberId, waId, prefijoMensaje);

  // --- Hola → categoría → Pozole → Agregar → cantidad «2».
  const { mensaje: bienvenida } = await paso(
    { texto: 'Hola' },
    'bienvenida con la lista de categorías',
    (texto, m) => m.tipo === 'list' && texto.includes('Bienvenido a') && texto.includes('Platos'),
  );
  const categoria = filasDeLista(bienvenida).find((f) => f.title === 'Platos');
  const { mensaje: platillos } = await paso(
    { seleccion: categoria!.id },
    'lista de platillos de Platos',
    (texto, m) => m.tipo === 'list' && texto.includes('Platos: elige un platillo.'),
  );
  const pozole = filasDeLista(platillos).find((f) => f.title === 'Pozole');
  const { mensaje: detallePozole } = await paso(
    { seleccion: pozole!.id },
    'botones del detalle de Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('Agregar') && texto.includes('Ver platillos'),
  );
  const { mensaje: cantidadPozole } = await paso(
    { boton: botonDe(detallePozole, 'Agregar').id },
    'pregunta de cantidad de Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  const { mensaje: agregadoPozole } = await paso(
    { boton: botonDe(cantidadPozole, '2').id },
    'confirmación de 2x Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('2x Pozole agregado'),
  );

  // --- Agregar más → categoría → Tacos → Agregar → cantidad «1».
  const { mensaje: categorias } = await paso(
    { boton: botonDe(agregadoPozole, 'Agregar más').id },
    'lista de categorías tras Agregar más',
    (texto, m) => m.tipo === 'list' && texto.includes('Platos'),
  );
  const { mensaje: platillos2 } = await paso(
    { seleccion: filasDeLista(categorias).find((f) => f.title === 'Platos')!.id },
    'lista de platillos de Platos (2.ª vez)',
    (texto, m) => m.tipo === 'list' && texto.includes('Platos: elige un platillo.'),
  );
  const { mensaje: detalleTacos } = await paso(
    { seleccion: filasDeLista(platillos2).find((f) => f.title === 'Tacos')!.id },
    'botones del detalle de Tacos',
    (texto, m) => m.tipo === 'button' && texto.includes('Agregar') && texto.includes('Ver platillos'),
  );
  const { mensaje: cantidadTacos } = await paso(
    { boton: botonDe(detalleTacos, 'Agregar').id },
    'pregunta de cantidad de Tacos',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  await paso(
    { boton: botonDe(cantidadTacos, '1').id },
    'confirmación de 1x Tacos',
    (texto, m) => m.tipo === 'button' && texto.includes('1x Tacos agregado'),
  );

  // --- Resumen del carrito con los tres botones (RF-01).
  const { mensaje: resumen } = await paso(
    { texto: 'carrito' },
    'botones del resumen del carrito',
    (texto, m) => m.tipo === 'button' && texto.includes('Editar carrito'),
  );
  expect(botonesDe(resumen).map((b) => b.title)).toEqual(['Agregar más', 'Editar carrito', 'Terminar pedido']);

  // --- Editar carrito → Pozole → Cambiar cantidad → «3»: aviso y resumen con el total recalculado (RF-08).
  const { mensaje: lineas } = await paso(
    { boton: botonDe(resumen, 'Editar carrito').id },
    'lista de líneas del carrito',
    (texto, m) => m.tipo === 'list' && texto.includes('¿Qué platillo quieres cambiar?'),
  );
  const filaPozole = filasDeLista(lineas).find((f) => f.title.startsWith('2x Pozole'));
  expect(filaPozole?.id).toMatch(/^edl:[0-9a-f]{32}$/);
  expect(filaPozole?.description).toBe('$190.00');
  const { mensaje: detalleLinea } = await paso(
    { seleccion: filaPozole!.id },
    'detalle de la línea de Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Qué quieres hacer?') && texto.includes('Cambiar cantidad'),
  );
  expect(botonesDe(detalleLinea).map((b) => b.title)).toEqual(['Quitar', 'Cambiar cantidad', 'Volver al carrito']);
  await paso(
    { boton: botonDe(detalleLinea, 'Cambiar cantidad').id },
    'pregunta de la nueva cantidad',
    (texto, m) => m.tipo === 'text' && texto.includes('Llevas 2. ¿Cuántos quieres?'),
  );
  const { mensaje: tras, nuevos: trasCambio } = await paso(
    { texto: '3' },
    'resumen con 3x Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('Editar carrito'),
  );
  expect(trasCambio.some((m) => m.tipo === 'text' && textoPlano(m) === 'Listo: 3x Pozole.')).toBe(true);
  const textoResumen = textoPlano(trasCambio.find((m) => m.tipo === 'text' && textoPlano(m).startsWith('🛒'))!);
  expect(textoResumen).toContain('3x Pozole · $285.00');
  expect(textoResumen).toContain('1x Tacos · $40.00');
  expect(textoResumen).toContain('Total: $325.00');

  // --- Editar carrito → Tacos → Quitar: el resumen ya sólo tiene Pozole.
  const { mensaje: lineas2 } = await paso(
    { boton: botonDe(tras, 'Editar carrito').id },
    'lista de líneas del carrito (2.ª vez)',
    (texto, m) => m.tipo === 'list' && texto.includes('¿Qué platillo quieres cambiar?'),
  );
  const filaTacos = filasDeLista(lineas2).find((f) => f.title.startsWith('1x Tacos'));
  const { mensaje: detalleTacosLinea } = await paso(
    { seleccion: filaTacos!.id },
    'detalle de la línea de Tacos',
    (texto, m) => m.tipo === 'button' && texto.includes('1x Tacos') && texto.includes('Quitar'),
  );
  const { mensaje: trasQuitar, nuevos: trasQuitarNuevos } = await paso(
    { boton: botonDe(detalleTacosLinea, 'Quitar').id },
    'resumen sin Tacos',
    (texto, m) => m.tipo === 'button' && texto.includes('Editar carrito'),
  );
  expect(trasQuitarNuevos.some((m) => m.tipo === 'text' && textoPlano(m) === 'Quitamos Tacos de tu carrito.')).toBe(true);
  const resumenSinTacos = textoPlano(trasQuitarNuevos.find((m) => m.tipo === 'text' && textoPlano(m).startsWith('🛒'))!);
  expect(resumenSinTacos).toContain('3x Pozole · $285.00');
  expect(resumenSinTacos).not.toContain('Tacos');
  expect(resumenSinTacos).toContain('Total: $285.00');

  // --- Terminar pedido → nombre → resumen final con tres botones → Confirmar pedido.
  await paso(
    { boton: botonDe(trasQuitar, 'Terminar pedido').id },
    'petición del nombre',
    (texto, m) => m.tipo === 'text' && texto.includes('por favor escribe tu nombre'),
  );
  const { mensaje: botonesResumen } = await paso(
    { texto: 'Ana López' },
    'botones del resumen final',
    (texto, m) => m.tipo === 'button' && texto.includes('Confirmar pedido'),
  );
  expect(cuerpoDe(botonesResumen)).toBe('¿Qué quieres hacer?');
  expect(botonesDe(botonesResumen).map((b) => b.title)).toEqual(['Confirmar pedido', 'Agregar más', 'Editar carrito']);
  const { mensaje: ticket } = await paso(
    { boton: botonDe(botonesResumen, 'Confirmar pedido').id },
    'ticket del pedido confirmado',
    (texto, m) => m.tipo === 'text' && texto.includes('✅ Pedido #'),
  );
  const textoTicket = textoPlano(ticket);
  const numero = /✅ Pedido #(\d+) confirmado/.exec(textoTicket)?.[1];
  expect(numero, `Número de pedido en el ticket: ${textoTicket}`).toBeDefined();
  expect(textoTicket).toContain('3x Pozole · $285.00');
  expect(textoTicket).not.toContain('Tacos');
  expect(textoTicket).toContain('Total: $285.00');

  // --- Caja (sesión del administrador de este navegador): el pedido con la cantidad editada. La tarjeta de Caja no
  // lleva líneas (017/RF-10), así que se comprueba el total de 3 × $95.00.
  await page.goto(`/r/${slug}/tablero/caja`);
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  const tarjeta = page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
  await expect(tarjeta).toBeVisible({ timeout: 10_000 });
  await expect(tarjeta).toContainText('WhatsApp');
  await expect(tarjeta).toContainText('Ana López');
  await expect(tarjeta).toContainText('$285.00');
});
