import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Outlet, Route, Routes, useLocation } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Identidad } from '../restaurante/api';
import type { SucursalDirectorio } from './api';
import { SucursalPublicaPagina } from './SucursalPublicaPagina';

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

function Portada() {
  const ubicacion = useLocation();
  return <p>portada {JSON.stringify(ubicacion.state)}</p>;
}

function montar(sucursal: string) {
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={consultas}>
      <MemoryRouter initialEntries={[`/r/la-esquina/s/${sucursal}`]}>
        <Routes>
          <Route path="/r/:slug" element={<Outlet context={identidad} />}>
            <Route index element={<Portada />} />
            <Route path="s/:sucursal" element={<SucursalPublicaPagina />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

afterEach(() => vi.unstubAllGlobals());

describe('SucursalPublicaPagina', () => {
  it('008/RF-11: mientras carga no redirige', async () => {
    let responder: (r: Response) => void = () => {};
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>((r) => (responder = r))));
    montar('sur');

    expect(await screen.findByText('Cargando…')).toBeInTheDocument();
    expect(screen.queryByText(/portada/)).toBeNull();

    responder(json([centro]));
    expect(await screen.findByText('portada {"sucursalNoDisponible":true}')).toBeInTheDocument();
  });

  it('012/RF-06: una sucursal activa muestra su menú (sin el aviso de la 008) y su WhatsApp', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => (String(url).endsWith('/menu') ? json({ categorias: [] }) : json([centro]))),
    );
    montar('centro');

    expect(await screen.findByRole('heading', { level: 1, name: 'Centro' })).toBeInTheDocument();
    expect(await screen.findByText('Por ahora no hay platillos disponibles en esta sucursal.')).toBeInTheDocument();
    expect(screen.queryByText('El menú en línea estará disponible pronto')).toBeNull();
    expect(screen.getByRole('link', { name: '+52 55 1234 5678' })).toHaveAttribute(
      'href',
      'https://wa.me/525512345678?text=Hola',
    );
    expect(screen.getByRole('link', { name: 'Ver todas las sucursales' })).toHaveAttribute('href', '/r/la-esquina');
  });

  it('008/RF-10: si el directorio no carga se ve el error y no redirige', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 500 })));
    montar('centro');

    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo cargar la sucursal. Inténtalo de nuevo.');
    expect(screen.queryByText(/portada/)).toBeNull();
  });
});
