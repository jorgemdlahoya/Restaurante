import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Outlet, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Identidad } from '../restaurante/api';
import type { SucursalDirectorio } from './api';
import type { MenuPublico } from './apiMenu';
import { PedidoPagina } from './PedidoPagina';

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

const menu: MenuPublico = {
  categorias: [
    {
      id: 'c1',
      nombre: 'Bebidas',
      platillos: [
        { id: 'p1', nombre: 'Agua de jamaica', descripcion: null, tipo: 'simple', varianteId: 'v1', precio: 33.33 },
        { id: 'p2', nombre: 'Refresco', descripcion: null, tipo: 'simple', varianteId: 'v2', precio: 0.1 },
      ],
    },
  ],
};

const json = (cuerpo: unknown) =>
  new Response(JSON.stringify(cuerpo), { status: 200, headers: { 'Content-Type': 'application/json' } });

function montar() {
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={consultas}>
      <MemoryRouter initialEntries={['/r/la-esquina/s/centro/pedido']}>
        <Routes>
          <Route path="/r/:slug" element={<Outlet context={identidad} />}>
            <Route path="s/:sucursal/pedido" element={<PedidoPagina />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => (String(url).endsWith('/menu') ? json(menu) : json([centro]))),
  );
});

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

describe('PedidoPagina', () => {
  it('012/RF-16: subtotal por línea y total', async () => {
    sessionStorage.setItem('carrito:la-esquina:centro', JSON.stringify({ v1: 3, v2: 3 }));
    montar();

    const agua = (await screen.findByRole('cell', { name: 'Agua de jamaica' })).closest('tr')!;
    expect(within(agua).getByText('$99.99')).toBeInTheDocument();
    const refresco = screen.getByRole('cell', { name: 'Refresco' }).closest('tr')!;
    expect(within(refresco).getByText('$0.30')).toBeInTheDocument();
    expect(screen.getByText('$100.29')).toBeInTheDocument();
  });

  it('012/RF-18: sin artículos muestra el aviso y el enlace al menú', async () => {
    montar();

    expect(await screen.findByText('Tu pedido está vacío')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver el menú' })).toHaveAttribute('href', '/r/la-esquina/s/centro');
  });

  it('013/RF-15: nombres accesibles por línea', async () => {
    sessionStorage.setItem('carrito:la-esquina:centro', JSON.stringify({ v: 2, lineas: [{ varianteId: 'v1', opcionIds: [], cantidad: 1 }] }));
    montar();

    expect(await screen.findByRole('button', { name: 'Agregar uno de Agua de jamaica' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Quitar uno de Agua de jamaica' })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }));
    expect(screen.getByRole('button', { name: 'Quitar uno de Agua de jamaica' })).toBeEnabled();
    await userEvent.click(screen.getByRole('button', { name: 'Quitar Agua de jamaica del pedido' }));
    expect(screen.getByText('Tu pedido está vacío')).toBeInTheDocument();
  });
});
