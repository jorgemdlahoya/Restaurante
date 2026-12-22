import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ErrorApi } from '../api/cliente';
import * as api from './apiTablero';
import type { PedidoCocina, ReimpresionTablero, TableroCocina } from './apiTablero';
import { PedidosCocina } from './TableroCocinaPagina';

vi.mock('../sesion/ProveedorSesion', () => ({
  useSesion: () => ({ sesion: { token: 'tok-1' } }),
}));

vi.mock('./apiTablero', async (original) => ({
  ...(await original<typeof import('./apiTablero')>()),
  obtenerCocina: vi.fn(),
  reimprimir: vi.fn(),
}));

const PEDIDO: PedidoCocina = {
  id: 'p-1',
  numero: 41,
  canal: 'Web',
  estado: 'EnPreparacion',
  creadoEn: '2026-11-24T18:00:00Z',
  lineas: [{ cantidad: 1, nombrePlatillo: 'Pozole rojo', nombreVariante: 'Grande', opciones: [] }],
};
const OTRO: PedidoCocina = { ...PEDIDO, id: 'p-2', numero: 42 };

const obtenerCocina = vi.mocked(api.obtenerCocina);
const reimprimir = vi.mocked(api.reimprimir);

function tablero(...pedidos: PedidoCocina[]): TableroCocina {
  return { zonaHoraria: 'UTC', pedidos };
}

function montar() {
  const cliente = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={cliente}>
      <PedidosCocina slugRestaurante="demo" sucursal="centro" />
    </QueryClientProvider>,
  );
}

const tarjeta = (numero: number) => screen.getByRole('article', { name: `Pedido #${numero}` });

async function tocarReimprimir(numero: number) {
  await userEvent.click(within(await screen.findByRole('article', { name: `Pedido #${numero}` })).getByRole('button', { name: 'Reimprimir' }));
}

describe('PedidosCocina: reimpresión (030)', () => {
  beforeEach(() => {
    obtenerCocina.mockReset();
    reimprimir.mockReset();
  });

  it('030/RF-17: TableroCocinaPagina envía estacion «Cocina» y muestra «Reimpresión enviada a Cocina»', async () => {
    obtenerCocina.mockResolvedValue(tablero(PEDIDO, OTRO));
    reimprimir.mockResolvedValueOnce({ trabajoId: 't1', pedidoId: 'p-1', estacion: 'Cocina' });
    montar();

    await tocarReimprimir(41);
    expect(await within(tarjeta(41)).findByRole('status')).toHaveTextContent('Reimpresión enviada a Cocina');
    expect(reimprimir).toHaveBeenCalledWith('tok-1', 'demo', 'centro', 'p-1', 'Cocina');
    expect(within(tarjeta(42)).queryByRole('status')).toBeNull();
    expect(obtenerCocina).toHaveBeenCalledTimes(1);
  });

  it('030/RF-13: un 409 muestra su detail en esa tarjeta', async () => {
    obtenerCocina.mockResolvedValue(tablero(PEDIDO, OTRO));
    reimprimir.mockRejectedValueOnce(new ErrorApi(409, 'Conflicto', 'Ya hay un ticket de Cocina esperando impresión'));
    montar();

    await tocarReimprimir(41);
    expect(await within(tarjeta(41)).findByRole('alert')).toHaveTextContent('Ya hay un ticket de Cocina esperando impresión');
    expect(within(tarjeta(42)).queryByRole('alert')).toBeNull();
  });

  it('030/RF-14: mientras está en curso, Reimprimir está desactivado en esa tarjeta', async () => {
    obtenerCocina.mockResolvedValue(tablero(PEDIDO, OTRO));
    let resolver: (r: ReimpresionTablero) => void = () => {};
    reimprimir.mockReturnValueOnce(new Promise((r) => (resolver = r)));
    montar();

    await tocarReimprimir(41);
    await waitFor(() => expect(within(tarjeta(41)).getByRole('button', { name: 'Reimprimir' })).toBeDisabled());
    expect(within(tarjeta(42)).getByRole('button', { name: 'Reimprimir' })).toBeEnabled();
    resolver({ trabajoId: 't1', pedidoId: 'p-1', estacion: 'Cocina' });
    await waitFor(() => expect(within(tarjeta(41)).getByRole('button', { name: 'Reimprimir' })).toBeEnabled());
  });
});
