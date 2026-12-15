import { test, expect, type Page } from '@playwright/test';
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

// Flujo real de la feature 026 contra el sistema levantado: el administrador arma un platillo con un grupo obligatorio
// «Elige 2» y uno opcional «Hasta 1»; el cliente lo agrega por el webhook firmado de WhatsApp eligiendo opciones, salta
// el opcional con «Ninguno», da la cantidad, ve las opciones en el resumen final y en el ticket, confirma y el pedido
// llega a Caja con el total con extras (y a Cocina con sus opciones). Los ids de filas y botones se leen del buzón,
// nunca se construyen. El teléfono del cliente es único por ejecución.

// Sin ambas variables el webhook responde 404: fallar con un mensaje claro y no saltar en silencio.
test.beforeAll(exigirVariablesWhatsApp);

// Crea un grupo en el catálogo de Modificadores y le agrega sus opciones (nombre, costo extra) en el orden dado.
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

// Vincula un grupo a todo el platillo, desde «Modificadores» del platillo.
async function vincularGrupo(page: Page, grupo: string) {
  await page.getByLabel('Aplicar a').selectOption({ label: 'Todo el platillo' });
  await page.getByLabel('Grupo', { exact: true }).selectOption({ label: grupo });
  await page.getByRole('button', { name: 'Agregar grupo' }).click();
  const seccion = page.getByRole('region', { name: 'Todo el platillo', exact: true });
  await expect(seccion.getByRole('listitem').filter({ hasText: grupo })).toBeVisible();
}

test('026/RF-07: el cliente pide por WhatsApp un platillo con modificadores', async ({ page, request }) => {
  test.setTimeout(150_000);
  const { phoneNumberId, waId, prefijoMensaje } = identificadores();
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-wa-opc');
  await asignarPhoneNumberId(page, slug, phoneNumberId);

  // Menú (restaurante nuevo): Pozole de $95.00 con «Proteína» (Elige 2: Pollo, Cerdo +$10.00, Res +$15.00) y «Salsa»
  // (Hasta 1: Verde, Roja +$5.00), las dos vinculadas a todo el platillo.
  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Platos', '1');
  await fila(page, 'Platos').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Pozole', '95');
  await crearGrupo(page, slug, 'Proteína', '2', '2', [
    { nombre: 'Pollo', costo: '0' },
    { nombre: 'Cerdo', costo: '10' },
    { nombre: 'Res', costo: '15' },
  ]);
  await crearGrupo(page, slug, 'Salsa', '0', '1', [
    { nombre: 'Verde', costo: '0' },
    { nombre: 'Roja', costo: '5' },
  ]);
  await page.goto(`/r/${slug}/menu/categorias`);
  await fila(page, 'Platos').getByRole('link', { name: 'Platillos' }).click();
  await fila(page, 'Pozole').getByRole('link', { name: 'Modificadores' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Modificadores de Pozole' })).toBeVisible();
  await vincularGrupo(page, 'Proteína');
  await vincularGrupo(page, 'Salsa');

  const paso = conversacion(request, phoneNumberId, waId, prefijoMensaje);

  // --- Hola → categoría → platillo → Agregar.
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
  expect(pozole?.id).toMatch(/^pla:[0-9a-f]{32}$/);
  const { mensaje: detalle } = await paso(
    { seleccion: pozole!.id },
    'botones del detalle de Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('Agregar') && texto.includes('Ver platillos'),
  );

  // --- Grupo obligatorio «Elige 2» (con una sola variante el bot salta la lista de tamaños).
  const { mensaje: proteina } = await paso(
    { boton: botonDe(detalle, 'Agregar').id },
    'lista del grupo Proteína',
    (texto, m) => m.tipo === 'list' && texto.includes('Proteína: Elige 2'),
  );
  expect(cuerpoDe(proteina)).toBe('Proteína: Elige 2');
  const filasProteina = filasDeLista(proteina);
  expect(filasProteina.map((f) => f.title)).toEqual(['Pollo', 'Cerdo', 'Res']);
  for (const f of filasProteina) {
    expect(f.id).toMatch(/^opc:[0-9a-f]{32}$/);
  }
  expect(filasProteina.find((f) => f.title === 'Res')?.description).toBe('+$15.00');

  // Primera opción: la lista sigue en el grupo y muestra lo elegido, con «↩️ Volver a elegir».
  const { mensaje: parcial } = await paso(
    { seleccion: filasProteina.find((f) => f.title === 'Res')!.id },
    'grupo Proteína con una elegida',
    (texto, m) => m.tipo === 'list' && texto.includes('Llevas 1: Res'),
  );
  expect(cuerpoDe(parcial)).toBe('Proteína: Elige 2\nLlevas 1: Res');
  expect(filasDeLista(parcial).map((f) => f.title)).toEqual(['Pollo', 'Cerdo', '↩️ Volver a elegir']);

  // Segunda opción: al llegar al máximo el bot avanza solo al grupo opcional «Salsa».
  const { mensaje: salsa } = await paso(
    { seleccion: filasDeLista(parcial).find((f) => f.title === 'Pollo')!.id },
    'lista del grupo Salsa',
    (texto, m) => m.tipo === 'list' && texto.includes('Salsa: Hasta 1'),
  );
  const filasSalsa = filasDeLista(salsa);
  expect(filasSalsa.map((f) => f.title)).toEqual(['Verde', 'Roja', 'Ninguno']);
  expect(filasSalsa.find((f) => f.title === 'Ninguno')?.id).toMatch(/^opc-listo:[0-9a-f]{32}$/);

  // «Ninguno» salta el grupo opcional: sigue la cantidad.
  const { mensaje: cantidad } = await paso(
    { seleccion: filasSalsa.find((f) => f.title === 'Ninguno')!.id },
    'pregunta de cantidad',
    (texto, m) => m.tipo === 'button' && texto.includes('¿Cuántos quieres?'),
  );
  const { mensaje: agregado } = await paso(
    { boton: botonDe(cantidad, '2').id },
    'confirmación de 2x Pozole',
    (texto, m) => m.tipo === 'button' && texto.includes('2x Pozole') && texto.includes('agregado'),
  );

  // --- Terminar pedido → nombre → resumen final con las opciones (RF-17). Orden canónico: Pollo antes que Res.
  await paso(
    { boton: botonDe(agregado, 'Terminar pedido').id },
    'petición del nombre',
    (texto, m) => m.tipo === 'text' && texto.includes('por favor escribe tu nombre'),
  );
  const { mensaje: botonesResumen, nuevos: resumenFinal } = await paso(
    { texto: 'Ana López' },
    'botones del resumen final',
    (texto, m) => m.tipo === 'button' && texto.includes('Confirmar pedido'),
  );
  const resumen = resumenFinal.find((m) => m.tipo === 'text');
  expect(resumen, 'Mensaje de texto con el resumen final').toBeDefined();
  const textoResumen = textoPlano(resumen!);
  // 2 × ($95.00 + $0.00 Pollo + $15.00 Res).
  expect(textoResumen).toContain('2x Pozole · $220.00\n   + Pollo\n   + Res');
  expect(textoResumen).toContain('Total: $220.00');
  expect(botonesDe(botonesResumen).map((b) => b.title)).toEqual(['Confirmar pedido', 'Agregar más', 'Editar carrito']);

  // --- Confirmar: el ticket también lleva las opciones.
  const { mensaje: ticket } = await paso(
    { boton: botonDe(botonesResumen, 'Confirmar pedido').id },
    'ticket del pedido confirmado',
    (texto, m) => m.tipo === 'text' && texto.includes('✅ Pedido #'),
  );
  const textoTicket = textoPlano(ticket);
  const numero = /✅ Pedido #(\d+) confirmado/.exec(textoTicket)?.[1];
  expect(numero, `Número de pedido en el ticket: ${textoTicket}`).toBeDefined();
  expect(textoTicket).toContain('2x Pozole · $220.00\n   + Pollo\n   + Res');
  expect(textoTicket).toContain('Total: $220.00');

  // --- Caja (sesión del administrador de este navegador): el pedido con el total con extras (RF-19). La tarjeta de Caja no
  // lleva líneas (017/RF-10).
  await page.goto(`/r/${slug}/tablero/caja`);
  await expect(page.getByRole('heading', { level: 1, name: 'Caja' })).toBeVisible();
  const tarjetaCaja = page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
  await expect(tarjetaCaja).toBeVisible({ timeout: 10_000 });
  await expect(tarjetaCaja).toContainText('WhatsApp');
  await expect(tarjetaCaja).toContainText('$220.00');

  // --- Cocina: la tarjeta muestra las opciones de la línea.
  await page.goto(`/r/${slug}/tablero/cocina`);
  await expect(page.getByRole('heading', { level: 1, name: 'Cocina' })).toBeVisible();
  const tarjetaCocina = page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
  await expect(tarjetaCocina).toBeVisible({ timeout: 10_000 });
  await expect(tarjetaCocina).toContainText('Proteína: Pollo');
  await expect(tarjetaCocina).toContainText('Proteína: Res');
});
