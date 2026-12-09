import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Outlet, Route, Routes, useLocation } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Identidad } from '../restaurante/api';
import type { SucursalDirectorio } from './api';
import { DirectorioPagina } from './DirectorioPagina';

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

const json = (cuerpo: unknown) =>
  new Response(JSON.stringify(cuerpo), { status: 200, headers: { 'Content-Type': 'application/json' } });

const nuevoCliente = () => new QueryClient({ defaultOptions: { queries: { retry: false } } });

function montar(consultas: QueryClient, estado?: unknown) {
  render(
    <QueryClientProvider client={consultas}>
      <MemoryRouter initialEntries={[{ pathname: '/r/la-esquina', state: estado }]}>
        <Routes>
          <Route path="/r/:slug" element={<Outlet context={identidad} />}>
            <Route index element={<DirectorioPagina />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

afterEach(() => vi.unstubAllGlobals());

describe('DirectorioPagina', () => {
  it('008/RF-09: si falla el refresco las tarjetas siguen y se ve el error', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValueOnce(json([centro]))
        .mockImplementation(async () => new Response(null, { status: 500 })),
    );
    const consultas = nuevoCliente();
    montar(consultas);

    expect(await screen.findByRole('article', { name: 'Centro' })).toBeInTheDocument();
    await consultas.refetchQueries({ queryKey: ['directorio', 'la-esquina'] });

    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo cargar el directorio. Inténtalo de nuevo.');
    expect(screen.getByRole('article', { name: 'Centro' })).toBeInTheDocument();
  });

  it('008/RF-08: sin sucursales se ve el aviso', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json([])));
    montar(nuevoCliente());
    expect(await screen.findByText('Por ahora no hay sucursales disponibles.')).toBeInTheDocument();
  });

  it('008/RF-11: al volver de una sucursal no disponible se ve el aviso', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json([])));
    montar(nuevoCliente(), { sucursalNoDisponible: true });
    expect(await screen.findByRole('status')).toHaveTextContent('Esa sucursal no está disponible.');
  });

  it('008/RF-11: el aviso no reaparece al recargar', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json([])));
    let estadoHistorial: unknown = 'sin-leer';
    function Sonda() {
      estadoHistorial = useLocation().state;
      return null;
    }
    render(
      <QueryClientProvider client={nuevoCliente()}>
        <MemoryRouter initialEntries={[{ pathname: '/r/la-esquina', state: { sucursalNoDisponible: true } }]}>
          <Sonda />
          <Routes>
            <Route path="/r/:slug" element={<Outlet context={identidad} />}>
              <Route index element={<DirectorioPagina />} />
            </Route>
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole('status')).toHaveTextContent('Esa sucursal no está disponible.');
    await waitFor(() => expect(estadoHistorial).toBeNull());
    expect(screen.getByRole('status')).toHaveTextContent('Esa sucursal no está disponible.');
  });

  it('008/RF-05: la petición del directorio no envía token', async () => {
    const fetch = vi.fn(async (_url: RequestInfo | URL, _init?: RequestInit) => json([centro]));
    vi.stubGlobal('fetch', fetch);
    montar(nuevoCliente());
    await screen.findByRole('article', { name: 'Centro' });
    const [url, init] = fetch.mock.calls[0];
    expect(String(url)).toMatch(/\/api\/r\/la-esquina\/directorio$/);
    expect(new Headers(init?.headers).has('Authorization')).toBe(false);
  });
});
