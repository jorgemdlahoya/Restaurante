import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Rol } from '../api/auth';
import { ROLES_IMPRESORAS } from '../impresoras/ImpresorasPagina';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { InicioRestaurante } from './InicioRestaurante';
import { MENSAJE_SIN_SUCURSALES } from './LoginRestaurante';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

function montar(rol: Rol, sucursales = [{ slug: 'centro', nombre: 'Centro' }]) {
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
      ? { nombreUsuario: 'ana', rol, sucursales }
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
      const menu = await abrirMenu(rol);
      expect(within(menu).getByRole('link', { name: 'Impresoras' })).toHaveAttribute('href', '/r/la-esquina/impresoras');
    },
  );

  it.each<Rol>(['cajero', 'cocinero'])('021/RF-09: %s no ve el enlace "Impresoras"', async (rol) => {
    const menu = await abrirMenu(rol);
    expect(within(menu).getByRole('link', { name: 'Agotados' })).toBeInTheDocument();
    expect(within(menu).queryByRole('link', { name: 'Impresoras' })).not.toBeInTheDocument();
  });

  it('032/RF-08: Inicio muestra el título, «Abre el menú para ver las secciones.» y ningún enlace de sección fuera del menú', async () => {
    montar('administrador_general');
    expect(await screen.findByRole('heading', { level: 1, name: 'Inicio' })).toBeInTheDocument();
    expect(screen.getByText('Abre el menú para ver las secciones.')).toBeInTheDocument();
    const menu = screen.getByRole('dialog', { hidden: true });
    for (const enlace of screen.queryAllByRole('link', { hidden: true })) {
      expect(menu).toContainElement(enlace);
    }
  });

  it('032/RF-08: Inicio sigue mostrando el aviso de sin sucursales cuando mi-sesion no trae sucursales', async () => {
    montar('cajero', []);
    expect(await screen.findByRole('status')).toHaveTextContent(MENSAJE_SIN_SUCURSALES);
    expect(screen.getByText('Abre el menú para ver las secciones.')).toBeInTheDocument();
  });
});

async function abrirMenu(rol: Rol) {
  montar(rol);
  fireEvent.click(await screen.findByRole('button', { name: 'Abrir menú' }));
  return screen.getByRole('dialog');
}
