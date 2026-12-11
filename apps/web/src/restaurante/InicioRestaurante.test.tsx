import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Rol } from '../api/auth';
import { ROLES_IMPRESORAS } from '../impresoras/ImpresorasPagina';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { InicioRestaurante } from './InicioRestaurante';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

function montar(rol: Rol) {
  guardarSesion({
    token: 't',
    expiraEn: new Date(Date.now() + 3_600_000).toISOString(),
    nombreUsuario: 'ana',
    rol,
    slug: 'la-esquina',
    sucursalActiva: 'centro',
  });
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada) => {
    const url = new URL(String(entrada), 'http://localhost');
    const cuerpo = url.pathname.endsWith('/mi-sesion')
      ? { nombreUsuario: 'ana', rol, sucursales: [{ slug: 'centro', nombre: 'Centro' }] }
      : [];
    return new Response(JSON.stringify(cuerpo), { status: 200, headers: { 'Content-Type': 'application/json' } });
  });
  const enrutador = createMemoryRouter(
    [{ path: '/r/:slug', element: <Outlet context={IDENTIDAD} />, children: [{ path: 'inicio', element: <InicioRestaurante /> }] }],
    { initialEntries: ['/r/la-esquina/inicio'] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <RouterProvider router={enrutador} />
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

describe('InicioRestaurante', () => {
  afterEach(() => {
    borrarSesion();
    vi.restoreAllMocks();
  });

  it('021/RF-09: sólo los administradores gestionan impresoras', () => {
    expect(ROLES_IMPRESORAS).toEqual(['administrador_general', 'administrador_sucursal']);
  });

  it.each<Rol>(['administrador_general', 'administrador_sucursal'])(
    '021/RF-09: %s ve el enlace "Impresoras"',
    async (rol) => {
      montar(rol);
      expect(await screen.findByRole('link', { name: 'Impresoras' })).toHaveAttribute('href', '/r/la-esquina/impresoras');
    },
  );

  it.each<Rol>(['cajero', 'cocinero'])('021/RF-09: %s no ve el enlace "Impresoras"', async (rol) => {
    montar(rol);
    expect(await screen.findByRole('link', { name: 'Agotados' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Impresoras' })).not.toBeInTheDocument();
  });
});
