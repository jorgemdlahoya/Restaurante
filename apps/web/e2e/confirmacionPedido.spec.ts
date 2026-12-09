import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad } from './apiSimulada';
import { aviso, simularAviso } from './apiSimuladaAviso';
import {
  consultaDe,
  pedidoPublico,
  simularConfirmacion,
  type RespuestaConfirmacionSimulada,
  type RespuestaConsultaSimulada,
  type RespuestaReenvioSimulada,
} from './apiSimuladaConfirmacion';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import { platilloSimple, simularMenu, type MenuPublicoSimulado } from './apiSimuladaMenu';
import { pedidoRegistrado, simularRegistroPedido } from './apiSimuladaPedidos';

// Feature 016: confirmación del pedido web con el código enviado por WhatsApp.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursalDirectorio({ nombre: 'Centro', slug: 'centro' });
const AGUA = platilloSimple({ id: 'p-agua', nombre: 'Agua de jamaica', precio: 33.33 });
const MENU: MenuPublicoSimulado = { categorias: [{ id: 'c1', nombre: 'Antojitos', platillos: [AGUA] }] };
const RUTA_CONFIRMAR = '/r/la-esquina/s/centro/pedido/ped-1/confirmar';

type Opciones = {
  consulta?: RespuestaConsultaSimulada[];
  confirmaciones?: RespuestaConfirmacionSimulada[];
  reenvios?: RespuestaReenvioSimulada[];
};

async function simularBase(page: Page, opciones: Opciones) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await simularMenu(page, 'la-esquina', 'centro', MENU);
  await simularAviso(page, 'la-esquina', aviso());
  return simularConfirmacion(page, 'la-esquina', 'centro', 'ped-1', {
    consulta: opciones.consulta ?? [consultaDe(pedidoPublico())],
    confirmaciones: opciones.confirmaciones,
    reenvios: opciones.reenvios,
  });
}

/** Abre directamente la página de confirmación del pedido `ped-1` (sin pasar por el registro). */
async function abrirConfirmacion(page: Page, opciones: Opciones = {}) {
  const api = await simularBase(page, opciones);
  await page.goto(RUTA_CONFIRMAR);
  return api;
}

const campoCodigo = (page: Page) => page.getByRole('textbox', { name: 'Código' });
const botonConfirmar = (page: Page) => page.getByRole('button', { name: 'Confirmar pedido' });

test('016/RF-16: tras registrar va a la confirmación con número, total y terminación del teléfono', async ({ page }) => {
  await page.addInitScript(() => {
    if (!sessionStorage.getItem('__precargado')) {
      sessionStorage.setItem(
        'carrito:la-esquina:centro',
        JSON.stringify({ v: 2, lineas: [{ varianteId: 'v-p-agua', opcionIds: [], cantidad: 2 }] }),
      );
      sessionStorage.setItem('__precargado', '1');
    }
  });
  const api = await simularBase(page, {});
  await simularRegistroPedido(page, 'la-esquina', 'centro', [
    { tipo: 'registrado', pedido: pedidoRegistrado() },
  ]);
  await page.goto('/r/la-esquina/s/centro/pedido');
  await page.getByRole('textbox', { name: 'Nombre completo' }).fill('José Ñúñez');
  await page.getByRole('textbox', { name: 'Número de WhatsApp' }).fill('55 1234 5678');
  await page.getByRole('checkbox', { name: aviso().textoConsentimiento }).check();
  await page.getByRole('button', { name: /Enviar pedido/ }).click();

  await expect(page).toHaveURL(new RegExp(`${RUTA_CONFIRMAR}$`));
  await expect(page.getByText('Pedido #7 registrado')).toBeVisible();
  await expect(page.getByText('$111.66')).toBeVisible();
  await expect(page.getByText('Te enviamos un código de 4 dígitos al WhatsApp terminado en 5678')).toBeVisible();
  await expect(campoCodigo(page)).toBeVisible();
  await expect(botonConfirmar(page)).toBeEnabled();
  await expect(page.getByRole('button', { name: 'Reenviar código (te quedan 3)' })).toBeVisible();
  await expect(page.getByText('¿Tienes prisa? Escríbenos')).toBeVisible();
  await expect(page.getByRole('link', { name: '+52 55 1234 5678' })).toHaveAttribute(
    'href',
    'https://wa.me/525512345678?text=Hola',
  );
  expect(await page.evaluate(() => sessionStorage.getItem('carrito:la-esquina:centro'))).toBeNull();
  expect(api.peticiones.consultas.length).toBeGreaterThan(0);
  expect(api.peticiones.consultas[0].autorizacion).toBeUndefined();
});

test('016/RF-16: recargar la página conserva el estado del pedido', async ({ page }) => {
  const api = await abrirConfirmacion(page, {
    consulta: [consultaDe(pedidoPublico({ numero: 12, total: 70, telefonoTerminacion: '0042' }))],
  });

  await expect(page.getByText('Pedido #12 registrado')).toBeVisible();
  await page.reload();
  await expect(page.getByText('Pedido #12 registrado')).toBeVisible();
  await expect(page.getByText('$70.00')).toBeVisible();
  await expect(page.getByText('Te enviamos un código de 4 dígitos al WhatsApp terminado en 0042')).toBeVisible();
  await expect(campoCodigo(page)).toBeVisible();
  expect(api.peticiones.consultas.length).toBeGreaterThanOrEqual(2);
  expect(api.peticiones.consultas.every((p) => p.autorizacion === undefined)).toBe(true);
});

test('016/RF-18: el código correcto muestra Pedido confirmado sin campo de código', async ({ page }) => {
  const api = await abrirConfirmacion(page, {
    consulta: [
      consultaDe(pedidoPublico()),
      consultaDe(pedidoPublico({ estado: 'Confirmada', verificacion: null })),
    ],
    confirmaciones: [{ tipo: 'confirmado', numero: 7 }],
  });

  await campoCodigo(page).fill('4821');
  await botonConfirmar(page).click();

  await expect(page.getByRole('heading', { name: '¡Pedido #7 confirmado!' })).toBeVisible();
  await expect(page.getByText('Te avisaremos por WhatsApp cuando esté listo para recoger')).toBeVisible();
  await expect(campoCodigo(page)).toHaveCount(0);
  await expect(botonConfirmar(page)).toHaveCount(0);
  expect(api.peticiones.confirmaciones).toHaveLength(1);
  expect(api.peticiones.confirmaciones[0].cuerpo).toEqual({ codigo: '4821' });
  expect(api.peticiones.confirmaciones[0].autorizacion).toBeUndefined();

  await page.reload();
  await expect(page.getByRole('heading', { name: '¡Pedido #7 confirmado!' })).toBeVisible();
  await expect(campoCodigo(page)).toHaveCount(0);
});

test('016/RF-18: un pedido expirado lo explica y ofrece Ver el menú', async ({ page }) => {
  await abrirConfirmacion(page, {
    consulta: [consultaDe(pedidoPublico({ estado: 'Expirada', verificacion: null }))],
  });

  await expect(page.getByText('Tu pedido expiró. Vuelve a hacerlo')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Ver el menú' })).toHaveAttribute('href', '/r/la-esquina/s/centro');
  await expect(campoCodigo(page)).toHaveCount(0);
  await expect(botonConfirmar(page)).toHaveCount(0);

  await page.getByRole('link', { name: 'Ver el menú' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/s\/centro$/);
});
