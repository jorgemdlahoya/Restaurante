import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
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

  it('010/RF-11: al cambiar de sucursal desaparece el error del cambio anterior', async () => {
    vi.restoreAllMocks();
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada, init) => {
      const url = new URL(String(entrada), 'http://localhost');
      const json = (status: number, cuerpo: unknown) =>
        new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } });
      if (url.pathname.endsWith('/mi-sesion')) {
        return json(200, {
          nombreUsuario: 'ana',
          rol: 'cocinero',
          sucursales: [
            { slug: 'centro', nombre: 'Centro' },
            { slug: 'norte', nombre: 'Norte' },
          ],
        });
      }
      if (init?.method === 'PUT') {
        return json(500, { status: 500, title: 'Error' });
      }
      return json(200, {
        categorias: [
          {
            id: 'c1',
            nombre: 'Sopas',
            platillos: [{ id: 'p1', nombre: 'Pozole', agotado: false, variantes: [] }],
          },
        ],
      });
    });
    montar();

    const fila = await screen.findByRole('listitem', { name: 'Pozole' });
    await userEvent.click(within(fila).getByRole('button', { name: 'Agotado' }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Sucursal' }), 'centro');

    await screen.findByText('Pozole');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
