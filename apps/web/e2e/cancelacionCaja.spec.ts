import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import { pedidoCaja, simularTableroCaja, type OpcionesTablero, type PedidoTableroSimulado } from './apiSimuladaTablero';
import { simularHub } from './hubSimulado';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

// Feature 018 (WEB-06): cancelar pedidos desde la vista Caja.

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = { slug: 'centro', nombre: 'Centro' };
const ZONA = 'America/Mexico_City';
const MOTIVOS = [
  'Se agotó un ingrediente',
  'El cliente lo pidió',
  'Pedido duplicado',
  'La sucursal no puede atenderlo',
  'Otro',
];

function haceMinutos(minutos: number) {
  return new Date(Date.now() - minutos * 60_000 - 20_000).toISOString();
}

function pedido(page: Page, numero: number) {
  return page.getByRole('article', { name: `Pedido #${numero}`, exact: true });
}

function botonCancelar(page: Page, numero: number) {
  return pedido(page, numero).getByRole('button', { name: 'Cancelar', exact: true });
}

async function entrar(page: Page, rol: string) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol, sucursales: [CENTRO] });
  await simularSucursales(page, 'la-esquina', [sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' })]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

async function abrir(
  page: Page,
  vista: 'caja' | 'cocina',
  pedidos: PedidoTableroSimulado[],
  extra: Omit<OpcionesTablero, 'pedidos'> = {},
) {
  const api = await simularTableroCaja(page, 'la-esquina', 'centro', { pedidos, zonaHoraria: ZONA, ...extra });
  const hub = await simularHub(page, 'la-esquina', 'centro');
  await entrar(page, vista === 'caja' ? 'cajero' : 'cocinero');
  await page.goto(`/r/la-esquina/tablero/${vista}`);
  await expect(page.getByRole('heading', { level: 1, name: vista === 'caja' ? 'Caja' : 'Cocina' })).toBeVisible();
  return { api, hub };
}

const cancelaciones = (peticiones: { metodo: string; ruta: string; cuerpo?: unknown }[]) =>
  peticiones.filter((p) => p.metodo === 'POST' && p.ruta.endsWith('/cancelacion'));

test('018/RF-01: Cancelar aparece en pedidos Nuevo y En preparación y no en Lista para entregar', async ({ page }) => {
  await abrir(page, 'caja', [
    pedidoCaja({ id: 'p41', numero: 41, estado: 'Confirmada', creadoEn: haceMinutos(9) }),
    pedidoCaja({ id: 'p42', numero: 42, estado: 'EnPreparacion', creadoEn: haceMinutos(8) }),
    pedidoCaja({ id: 'p43', numero: 43, estado: 'ListaParaEntrega', creadoEn: haceMinutos(7) }),
  ]);

  await expect(botonCancelar(page, 41)).toBeVisible();
  await expect(botonCancelar(page, 42)).toBeVisible();
  await expect(pedido(page, 43)).toBeVisible();
  await expect(botonCancelar(page, 43)).toHaveCount(0);
});

test('018/RF-02: el diálogo muestra los cinco motivos; Sí, cancelar pedido se habilita al elegir uno y con Otro sólo con texto', async ({ page }) => {
  await abrir(page, 'caja', [pedidoCaja({ id: 'p41', numero: 41, creadoEn: haceMinutos(5) })]);

  await botonCancelar(page, 41).click();
  const dialogo = page.getByRole('dialog');
  await expect(dialogo.getByRole('heading', { name: 'Cancelar el pedido #41' })).toBeVisible();
  await expect(dialogo.getByRole('radio')).toHaveCount(5);
  for (const motivo of MOTIVOS) {
    await expect(dialogo.getByRole('radio', { name: motivo, exact: true })).toBeVisible();
  }
  const confirmar = dialogo.getByRole('button', { name: 'Sí, cancelar pedido' });
  await expect(confirmar).toBeDisabled();
  await expect(dialogo.getByRole('textbox', { name: 'Escribe el motivo' })).toHaveCount(0);

  await dialogo.getByRole('radio', { name: 'Pedido duplicado', exact: true }).check();
  await expect(confirmar).toBeEnabled();

  await dialogo.getByRole('radio', { name: 'Otro', exact: true }).check();
  const texto = dialogo.getByRole('textbox', { name: 'Escribe el motivo' });
  await expect(texto).toBeVisible();
  await expect(confirmar).toBeDisabled();
  await texto.fill('   ');
  await expect(confirmar).toBeDisabled();
  await texto.fill('Se fue la luz');
  await expect(confirmar).toBeEnabled();
});

test('018/RF-02: Volver cierra el diálogo sin enviar nada', async ({ page }) => {
  const { api } = await abrir(page, 'caja', [pedidoCaja({ id: 'p41', numero: 41, creadoEn: haceMinutos(5) })]);

  await botonCancelar(page, 41).click();
  const dialogo = page.getByRole('dialog');
  await dialogo.getByRole('radio', { name: 'Pedido duplicado', exact: true }).check();
  await dialogo.getByRole('button', { name: 'Volver' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(pedido(page, 41)).toBeVisible();
  expect(cancelaciones(api.peticiones)).toEqual([]);
});

test('018/RF-12: cancelar con Otro envía motivo y detalle, muestra Se avisó al cliente y el pedido desaparece; ✕ cierra el aviso', async ({ page }) => {
  const { api } = await abrir(page, 'caja', [
    pedidoCaja({ id: 'p41', numero: 41, estado: 'EnPreparacion', creadoEn: haceMinutos(5) }),
  ]);

  await botonCancelar(page, 41).click();
  const dialogo = page.getByRole('dialog');
  await dialogo.getByRole('radio', { name: 'Otro', exact: true }).check();
  await dialogo.getByRole('textbox', { name: 'Escribe el motivo' }).fill('Se fue la luz');
  await dialogo.getByRole('button', { name: 'Sí, cancelar pedido' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  const aviso = page.getByRole('status').filter({ hasText: 'Pedido #41 cancelado' });
  await expect(aviso).toHaveText(/Pedido #41 cancelado\. Se avisó al cliente\./);
  await expect(pedido(page, 41)).toHaveCount(0);
  expect(cancelaciones(api.peticiones)).toEqual([
    { metodo: 'POST', ruta: 'p41/cancelacion', cuerpo: { motivo: 'Otro', detalle: 'Se fue la luz' } },
  ]);

  await aviso.getByRole('button', { name: 'Cerrar aviso' }).click();
  await expect(page.getByText('Pedido #41 cancelado')).toHaveCount(0);
});

test('018/RF-03: en un pedido pagado el diálogo avisa de la devolución con el total', async ({ page }) => {
  await abrir(page, 'caja', [
    pedidoCaja({ id: 'p41', numero: 41, total: 1234.5, pagado: true, pagadoEn: haceMinutos(3), creadoEn: haceMinutos(5) }),
    pedidoCaja({ id: 'p42', numero: 42, total: 80, creadoEn: haceMinutos(4) }),
  ]);

  await botonCancelar(page, 41).click();
  await expect(page.getByRole('dialog')).toContainText('⚠ Este pedido ya se cobró: devuelve $1,234.50 al cliente.');
  await page.getByRole('dialog').getByRole('button', { name: 'Volver' }).click();

  await botonCancelar(page, 42).click();
  await expect(page.getByRole('dialog')).not.toContainText('Este pedido ya se cobró');
});

test('018/RF-12: con avisoEnviado false el aviso pide llamar al teléfono del cliente', async ({ page }) => {
  await abrir(
    page,
    'caja',
    [pedidoCaja({ id: 'p41', numero: 41, telefonoCliente: '5598765432', creadoEn: haceMinutos(5) })],
    { avisoEnviado: false },
  );

  await botonCancelar(page, 41).click();
  const dialogo = page.getByRole('dialog');
  await dialogo.getByRole('radio', { name: 'Se agotó un ingrediente', exact: true }).check();
  await dialogo.getByRole('button', { name: 'Sí, cancelar pedido' }).click();

  await expect(page.getByRole('status').filter({ hasText: 'Pedido #41 cancelado' })).toHaveText(
    /Pedido #41 cancelado\. No se pudo avisar al cliente: llámale al 5598765432\./,
  );
  await expect(pedido(page, 41)).toHaveCount(0);
});

test('018/RF-13: un 400 del servidor muestra el mensaje en el pedido y recarga el tablero', async ({ page }) => {
  const { api } = await abrir(
    page,
    'caja',
    [pedidoCaja({ id: 'p41', numero: 41, estado: 'EnPreparacion', creadoEn: haceMinutos(5) })],
    {
      acciones: [
        { status: 400, title: 'Solicitud inválida', detail: 'El pedido no se puede pasar de Lista para entregar a Cancelada' },
      ],
    },
  );
  await expect(pedido(page, 41)).toBeVisible();
  const lecturasAntes = api.peticiones.filter((p) => p.ruta === 'caja').length;

  await botonCancelar(page, 41).click();
  const dialogo = page.getByRole('dialog');
  await dialogo.getByRole('radio', { name: 'Pedido duplicado', exact: true }).check();
  await dialogo.getByRole('button', { name: 'Sí, cancelar pedido' }).click();

  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(pedido(page, 41)).toContainText('El pedido no se puede pasar de Lista para entregar a Cancelada');
  await expect.poll(() => api.peticiones.filter((p) => p.ruta === 'caja').length).toBeGreaterThan(lecturasAntes);
});

test('018/RF-09: un aviso actualizado de un pedido cancelado en otra caja lo quita de Cocina sin recargar', async ({ page }) => {
  const { api, hub } = await abrir(page, 'cocina', [
    pedidoCaja({ id: 'p41', numero: 41, estado: 'EnPreparacion', creadoEn: haceMinutos(5) }),
  ]);
  await expect(pedido(page, 41)).toBeVisible();

  api.actualizar('p41', { estado: 'Cancelada' });
  await hub.emitir('p41', 'actualizado');

  await expect(pedido(page, 41)).toHaveCount(0);
});

test('018/RF-07: en la vista Cocina no hay botón Cancelar', async ({ page }) => {
  await abrir(page, 'cocina', [
    pedidoCaja({ id: 'p41', numero: 41, estado: 'Confirmada', creadoEn: haceMinutos(6) }),
    pedidoCaja({ id: 'p42', numero: 42, estado: 'EnPreparacion', creadoEn: haceMinutos(5) }),
  ]);

  await expect(pedido(page, 41)).toBeVisible();
  await expect(pedido(page, 42)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Cancelar', exact: true })).toHaveCount(0);
});
