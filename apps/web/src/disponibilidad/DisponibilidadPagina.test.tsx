import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { DisponibilidadPagina } from './DisponibilidadPagina';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

function montar() {
  const enrutador = createMemoryRouter(
    [
      {
        path: '/r/:slug',
        element: <Outlet context={IDENTIDAD} />,
        children: [{ path: 'disponibilidad', element: <DisponibilidadPagina /> }],
      },
    ],
    { initialEntries: ['/r/la-esquina/disponibilidad'] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <RouterProvider router={enrutador} />
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

const consultadas: string[] = [];

function simularApi() {
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada) => {
    const url = new URL(String(entrada), 'http://localhost');
    const disponibilidad = /\/s\/([^/]+)\/disponibilidad$/.exec(url.pathname);
    let cuerpo: unknown = { status: 404, title: 'No encontrado' };
    let status = 404;
    if (url.pathname.endsWith('/mi-sesion')) {
      status = 200;
      cuerpo = {
        nombreUsuario: 'ana',
        rol: 'cocinero',
        sucursales: [
          { slug: 'centro', nombre: 'Centro' },
          { slug: 'norte', nombre: 'Norte' },
        ],
      };
    } else if (disponibilidad) {
      consultadas.push(disponibilidad[1]);
      status = 200;
      cuerpo = { categorias: [] };
    }
    return new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } });
  });
}

describe('DisponibilidadPagina', () => {
  beforeEach(() => {
    consultadas.length = 0;
    guardarSesion({
      token: 't',
      expiraEn: new Date(Date.now() + 3_600_000).toISOString(),
      nombreUsuario: 'ana',
      rol: 'cocinero',
      slug: 'la-esquina',
      sucursalActiva: 'norte',
    });
    simularApi();
  });

  afterEach(() => {
    borrarSesion();
    vi.restoreAllMocks();
  });

  it('010/RF-09: arranca en la sucursal activa de la sesión', async () => {
    montar();

    expect(await screen.findByRole('combobox', { name: 'Sucursal' })).toHaveValue('norte');
    await screen.findByText('No hay platillos a la venta en esta sucursal.');
    expect(consultadas).toEqual(['norte']);
  });
});
