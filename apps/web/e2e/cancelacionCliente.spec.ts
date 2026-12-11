import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad } from './apiSimulada';
import { aviso, simularAviso } from './apiSimuladaAviso';
import {
  consultaDe,
  pedidoPublico,
  simularConfirmacion,
  type RespuestaCancelacionSimulada,
  type RespuestaConsultaSimulada,
} from './apiSimuladaConfirmacion';
import { simularDirectorio, sucursalDirectorio } from './apiSimuladaDirectorio';
import { platilloSimple, simularMenu } from './apiSimuladaMenu';

// Feature 018 (WEB-06): el cliente cancela su pedido web pendiente desde la página de confirmación.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursalDirectorio({ nombre: 'Centro', slug: 'centro' });
const AGUA = platilloSimple({ id: 'p-agua', nombre: 'Agua de jamaica', precio: 33.33 });
const RUTA_CONFIRMAR = '/r/la-esquina/s/centro/pedido/ped-1/confirmar';
const CANCELADO = pedidoPublico({ estado: 'Cancelada', verificacion: null });

async function abrir(
  page: Page,
  opciones: { consulta?: RespuestaConsultaSimulada[]; cancelaciones?: RespuestaCancelacionSimulada[] } = {},
) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularDirectorio(page, 'la-esquina', [CENTRO]);
  await simularMenu(page, 'la-esquina', 'centro', { categorias: [{ id: 'c1', nombre: 'Antojitos', platillos: [AGUA] }] });
  await simularAviso(page, 'la-esquina', aviso());
  const api = await simularConfirmacion(page, 'la-esquina', 'centro', 'ped-1', {
    consulta: opciones.consulta ?? [consultaDe(pedidoPublico())],
    cancelaciones: opciones.cancelaciones ?? [{ tipo: 'cancelado', pedido: CANCELADO }],
  });
  await page.goto(RUTA_CONFIRMAR);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  return api;
}

const botonCancelarPedido = (page: Page) => page.getByRole('button', { name: 'Cancelar pedido' });
const botonReenviar = (page: Page) => page.getByRole('button', { name: /Reenviar código/ });

test('018/RF-14: con el pedido pendiente aparece Cancelar pedido debajo de Reenviar código y pide confirmación; Volver no envía nada', async ({ page }) => {
  const api = await abrir(page);

  await expect(botonReenviar(page)).toBeVisible();
  await expect(botonCancelarPedido(page)).toBeVisible();
  const reenviar = (await botonReenviar(page).boundingBox())!;
  const cancelar = (await botonCancelarPedido(page).boundingBox())!;
  expect(cancelar.y).toBeGreaterThan(reenviar.y);

  await botonCancelarPedido(page).click();
  await expect(page.getByText('¿Seguro que quieres cancelar el pedido #7?')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Sí, cancelar' })).toBeVisible();

  await page.getByRole('button', { name: 'Volver' }).click();
  await expect(page.getByText('¿Seguro que quieres cancelar el pedido #7?')).toHaveCount(0);
  await expect(botonCancelarPedido(page)).toBeVisible();
  expect(api.peticiones.cancelaciones).toEqual([]);
});

test('018/RF-15: Sí, cancelar envía la cancelación sin token y muestra Pedido #N cancelado sin código ni botones', async ({ page }) => {
  const api = await abrir(page);

  await botonCancelarPedido(page).click();
  await page.getByRole('button', { name: 'Sí, cancelar' }).click();

  await expect(page.getByRole('heading', { name: 'Pedido #7 cancelado' })).toBeVisible();
  await expect(page.getByRole('textbox', { name: 'Código' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Confirmar pedido' })).toHaveCount(0);
  await expect(botonReenviar(page)).toHaveCount(0);
  await expect(botonCancelarPedido(page)).toHaveCount(0);
  expect(api.peticiones.cancelaciones).toEqual([{ cuerpo: null, autorizacion: undefined }]);
});

test('018/RF-16: un 409 muestra el mensaje y vuelve a pedir el pedido para mostrar su estado real', async ({ page }) => {
  const api = await abrir(page, {
    consulta: [
      consultaDe(pedidoPublico()),
      consultaDe(pedidoPublico({ estado: 'Expirada', verificacion: null })),
    ],
    cancelaciones: [{ tipo: 'conflicto', detalle: 'Tu pedido expiró. Vuelve a hacerlo' }],
  });
  const consultasAntes = api.peticiones.consultas.length;

  await botonCancelarPedido(page).click();
  await page.getByRole('button', { name: 'Sí, cancelar' }).click();

  await expect(page.getByText('Tu pedido expiró. Vuelve a hacerlo')).toBeVisible();
  await expect.poll(() => api.peticiones.consultas.length).toBeGreaterThan(consultasAntes);
  await expect(page.getByRole('textbox', { name: 'Código' })).toHaveCount(0);
  await expect(botonCancelarPedido(page)).toHaveCount(0);
});

test('018/RF-17: abrir el enlace de un pedido cancelado muestra Pedido #N cancelado', async ({ page }) => {
  await abrir(page, { consulta: [consultaDe(CANCELADO)] });

  await expect(page.getByRole('heading', { name: 'Pedido #7 cancelado' })).toBeVisible();
  await expect(page.getByText('Este pedido ya no se puede confirmar')).toHaveCount(0);
  await expect(page.getByRole('textbox', { name: 'Código' })).toHaveCount(0);
  await expect(botonCancelarPedido(page)).toHaveCount(0);
});
