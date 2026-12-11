import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor } from '@testing-library/react';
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
