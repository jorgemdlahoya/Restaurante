import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ErrorApi } from '../api/cliente';
import * as api from './apiTablero';
import type { PedidoCaja as Pedido, TableroCaja } from './apiTablero';
import { PedidosCaja, textoAvisoCancelacion } from './TableroCajaPagina';

vi.mock('../sesion/ProveedorSesion', () => ({
  useSesion: () => ({ sesion: { token: 'tok-1' } }),
}));

vi.mock('./apiTablero', async (original) => ({
  ...(await original<typeof import('./apiTablero')>()),
  obtenerCaja: vi.fn(),
  cancelarPedido: vi.fn(),
  reimprimir: vi.fn(),
}));

describe('textoAvisoCancelacion', () => {
  it('018/RF-12: con el aviso enviado dice que se avisó al cliente', () => {
    expect(textoAvisoCancelacion({ numero: 41, telefono: '5512345678', avisoEnviado: true })).toBe(
      'Pedido #41 cancelado. Se avisó al cliente.',
    );
  });

  it('018/RF-12: sin aviso pide llamar al teléfono del cliente', () => {
    expect(textoAvisoCancelacion({ numero: 41, telefono: '5512345678', avisoEnviado: false })).toBe(
      'Pedido #41 cancelado. No se pudo avisar al cliente: llámale al 5512345678.',
    );
  });

  it('018/RF-03: con devolución añade al final cuánto devolver al cliente', () => {
    expect(textoAvisoCancelacion({ numero: 41, telefono: '5512345678', avisoEnviado: true, devolver: 1234.5 })).toBe(
      'Pedido #41 cancelado. Se avisó al cliente. Devuelve $1,234.50 al cliente.',
    );
  });
});

const PEDIDO: Pedido = {
  id: 'p-1',
  numero: 41,
  canal: 'Web',
  estado: 'Confirmada',
  creadoEn: '2026-11-24T18:00:00Z',
  nombreCliente: 'José',
  telefonoCliente: '5512345678',
  total: 1234.5,
  pagado: false,
  pagadoEn: null,
  avisoListaFallido: false,
};
const OTRO: Pedido = { ...PEDIDO, id: 'p-2', numero: 42 };

const obtenerCaja = vi.mocked(api.obtenerCaja);
const cancelarPedido = vi.mocked(api.cancelarPedido);

function tablero(...pedidos: Pedido[]): TableroCaja {
  return { zonaHoraria: 'UTC', pedidos };
}

function montar() {
  const cliente = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={cliente}>
      <PedidosCaja slugRestaurante="demo" sucursal="centro" />
    </QueryClientProvider>,
  );
  return cliente;
}

/** Simula el refresco por SignalR: la consulta devuelve otra lista y se recarga. */
async function refrescar(cliente: QueryClient, lista: TableroCaja) {
  obtenerCaja.mockResolvedValue(lista);
  await act(() => cliente.invalidateQueries());
}

async function abrirDialogo(numero: number) {
  const tarjeta = (await screen.findByText(`#${numero}`)).closest('article') ?? document.body;
  const boton = Array.from(tarjeta.querySelectorAll('button')).find((b) => b.textContent === 'Cancelar');
  await userEvent.click(boton ?? screen.getAllByRole('button', { name: 'Cancelar' })[0]);
}

describe('PedidosCaja: cancelación', () => {
  beforeEach(() => {
    obtenerCaja.mockReset();
    cancelarPedido.mockReset();
  });

  it('018/RF-03: si otra caja cobra el pedido con el diálogo abierto, el diálogo muestra el aviso de devolución', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO));
    const cliente = montar();
    await abrirDialogo(41);
    expect(screen.getByRole('dialog')).not.toHaveTextContent('Este pedido ya se cobró');

    await refrescar(cliente, tablero({ ...PEDIDO, pagado: true, pagadoEn: '2026-11-24T18:05:00Z' }));

    await waitFor(() =>
      expect(screen.getByRole('dialog')).toHaveTextContent('⚠ Este pedido ya se cobró: devuelve $1,234.50 al cliente.'),
    );
  });

  it('018/RF-03: si la respuesta dice pagado, el aviso de éxito añade Devuelve {total} al cliente', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO));
    cancelarPedido.mockResolvedValue({ id: 'p-1', estado: 'Cancelada', pagado: true, avisoEnviado: true });
    montar();
    await abrirDialogo(41);

    await userEvent.click(screen.getByRole('radio', { name: 'Pedido duplicado' }));
    await userEvent.click(screen.getByRole('button', { name: 'Sí, cancelar pedido' }));

    expect(await screen.findByRole('status')).toHaveTextContent(
      'Pedido #41 cancelado. Se avisó al cliente. Devuelve $1,234.50 al cliente.',
    );
  });

  it('018/RF-12: si la respuesta no está pagada, el aviso de éxito no menciona devolución', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO));
    cancelarPedido.mockResolvedValue({ id: 'p-1', estado: 'Cancelada', pagado: false, avisoEnviado: true });
    montar();
    await abrirDialogo(41);

    await userEvent.click(screen.getByRole('radio', { name: 'Pedido duplicado' }));
    await userEvent.click(screen.getByRole('button', { name: 'Sí, cancelar pedido' }));

    const aviso = await screen.findByRole('status');
    expect(aviso).toHaveTextContent('Pedido #41 cancelado. Se avisó al cliente.');
    expect(aviso).not.toHaveTextContent('Devuelve');
  });

  it('018/RF-07: si otra caja cancela el pedido con el diálogo abierto, el diálogo se cierra', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO, OTRO));
    const cliente = montar();
    await abrirDialogo(41);
    expect(screen.getByRole('dialog')).toBeInTheDocument();

    await refrescar(cliente, tablero(OTRO));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(screen.getByText('#42')).toBeInTheDocument();
  });

  it('018/RF-07: un 400 de cancelación cierra el diálogo y deja el error en la tarjeta', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO));
    cancelarPedido.mockRejectedValue(new ErrorApi(400, 'Solicitud inválida', 'El pedido no se puede pasar de Lista a Cancelada'));
    montar();
    await abrirDialogo(41);

    await userEvent.click(screen.getByRole('radio', { name: 'Pedido duplicado' }));
    await userEvent.click(screen.getByRole('button', { name: 'Sí, cancelar pedido' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(await screen.findByText('El pedido no se puede pasar de Lista a Cancelada')).toBeInTheDocument();
  });
});

const reimprimir = vi.mocked(api.reimprimir);

function tarjeta(numero: number) {
  return screen.getByRole('article', { name: `Pedido #${numero}` });
}

async function reimprimirCocina(numero: number) {
  await userEvent.click(within(await screen.findByRole('article', { name: `Pedido #${numero}` })).getByRole('button', { name: 'Reimprimir' }));
  await userEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cocina' }));
}

describe('PedidosCaja: reimpresión (030)', () => {
  beforeEach(() => {
    obtenerCaja.mockReset();
    reimprimir.mockReset();
  });

  it('030/RF-13: TableroCajaPagina muestra el detail del 409 en ese pedido y el genérico ante un error de red', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO, OTRO));
    reimprimir.mockRejectedValueOnce(new ErrorApi(409, 'Conflicto', 'Ya hay un ticket de Cocina esperando impresión'));
    montar();

    await reimprimirCocina(41);
    expect(await within(tarjeta(41)).findByRole('alert')).toHaveTextContent('Ya hay un ticket de Cocina esperando impresión');
    expect(reimprimir).toHaveBeenCalledWith('tok-1', 'demo', 'centro', 'p-1', 'Cocina');

    reimprimir.mockRejectedValueOnce(new TypeError('Failed to fetch'));
    await reimprimirCocina(42);
    expect(await within(tarjeta(42)).findByRole('alert')).toHaveTextContent('No se pudo reimprimir el ticket.');
  });

  it('030/RF-12: el aviso y el error de un pedido no aparecen en otro pedido del tablero', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO, OTRO));
    reimprimir.mockResolvedValueOnce({ trabajoId: 't1', pedidoId: 'p-1', estacion: 'Cocina' });
    montar();

    await reimprimirCocina(41);
    expect(await within(tarjeta(41)).findByRole('status')).toHaveTextContent('Reimpresión enviada a Cocina');
    expect(within(tarjeta(42)).queryByRole('status')).toBeNull();
    expect(within(tarjeta(42)).queryByRole('alert')).toBeNull();

    reimprimir.mockRejectedValueOnce(new ErrorApi(409, 'Conflicto', 'Ya hay un ticket de Cocina esperando impresión'));
    await reimprimirCocina(42);
    expect(await within(tarjeta(42)).findByRole('alert')).toHaveTextContent('Ya hay un ticket de Cocina esperando impresión');
    expect(within(tarjeta(41)).queryByRole('alert')).toBeNull();
    // Empezar otra acción limpia el aviso anterior.
    expect(within(tarjeta(41)).queryByRole('status')).toBeNull();
  });

  it('030/RF-12: la reimpresión no recarga el tablero', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO));
    reimprimir.mockResolvedValueOnce({ trabajoId: 't1', pedidoId: 'p-1', estacion: 'Cocina' });
    montar();
    await reimprimirCocina(41);
    await within(tarjeta(41)).findByRole('status');
    expect(obtenerCaja).toHaveBeenCalledTimes(1);
  });

  it('030/RF-12: el aviso se descarta cuando su pedido sale del tablero y no reaparece si vuelve', async () => {
    obtenerCaja.mockResolvedValue(tablero(PEDIDO, OTRO));
    reimprimir.mockResolvedValueOnce({ trabajoId: 't1', pedidoId: 'p-1', estacion: 'Cocina' });
    const cliente = montar();
    await reimprimirCocina(41);
    await within(tarjeta(41)).findByRole('status');

    await refrescar(cliente, tablero(OTRO));
    await waitFor(() => expect(screen.queryByRole('article', { name: 'Pedido #41' })).toBeNull());
    await refrescar(cliente, tablero(PEDIDO, OTRO));
    await screen.findByRole('article', { name: 'Pedido #41' });

    expect(within(tarjeta(41)).queryByRole('status')).toBeNull();
  });
});
