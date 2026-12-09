import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Outlet, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Identidad } from '../restaurante/api';
import type { SucursalDirectorio } from './api';
import type { PedidoPublico } from './apiPedidos';
import { ConfirmarPedidoPagina } from './ConfirmarPedidoPagina';

const identidad = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null } as unknown as Identidad;

const centro: SucursalDirectorio = {
  nombre: 'Centro',
  slug: 'centro',
  direccion: 'Av. Juárez 1',
  whatsApp: '+525512345678',
  abierta: true,
  aceptaPedidos: true,
  estado: 'Abierto',
};

const pedido: PedidoPublico = {
  numero: 7,
  estado: 'PendienteConfirmacion',
  total: 111.66,
  telefonoTerminacion: '5678',
  verificacion: {
    venceEn: new Date(Date.now() + 10 * 60_000).toISOString(),
    intentosRestantes: 3,
    reenviosRestantes: 3,
    ultimoEnvioFallido: false,
  },
};

const json = (cuerpo: unknown) =>
  new Response(JSON.stringify(cuerpo), { status: 200, headers: { 'Content-Type': 'application/json' } });

function montar() {
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={consultas}>
      <MemoryRouter initialEntries={['/r/la-esquina/s/centro/pedido/ped-1/confirmar']}>
        <Routes>
          <Route path="/r/:slug" element={<Outlet context={identidad} />}>
            <Route path="s/:sucursal/pedido/:pedido/confirmar" element={<ConfirmarPedidoPagina />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => (String(url).endsWith('/pedidos/ped-1') ? json(pedido) : json([centro]))),
  );
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('ConfirmarPedidoPagina', () => {
  it('016/RF-16: el campo Código es numérico con autocompletado de un solo uso', async () => {
    montar();

    const campo = await screen.findByRole('textbox', { name: 'Código' });
    expect(campo).toHaveAttribute('inputmode', 'numeric');
    expect(campo).toHaveAttribute('autocomplete', 'one-time-code');
    expect(campo).toHaveAttribute('maxlength', '4');
    expect(screen.getByText('Pedido #7 registrado')).toBeInTheDocument();
  });
});
