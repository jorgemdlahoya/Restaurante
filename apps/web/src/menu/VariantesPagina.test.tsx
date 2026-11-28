import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { VariantesPagina } from './VariantesPagina';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

function montar() {
  const enrutador = createMemoryRouter(
    [
      {
        path: '/r/:slug',
        element: <Outlet context={IDENTIDAD} />,
        children: [{ path: 'menu/platillos/:platilloId/variantes', element: <VariantesPagina /> }],
      },
    ],
    { initialEntries: ['/r/la-esquina/menu/platillos/p1/variantes'] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <RouterProvider router={enrutador} />
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

function simularApi() {
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada) => {
    const url = new URL(String(entrada), 'http://localhost');
    let status = 404;
    let cuerpo: unknown = { status: 404, title: 'No encontrado' };
    if (url.pathname.endsWith('/platillos/p1')) {
      status = 200;
      cuerpo = {
        id: 'p1',
        categoriaId: 'c1',
        categoriaNombre: 'Bebidas',
        nombre: 'Agua de horchata',
        nombreCorto: null,
        descripcion: null,
        orden: 1,
        ingredientes: [],
        activo: true,
      };
    } else if (url.pathname.endsWith('/platillos/p1/variantes')) {
      status = 200;
      cuerpo = [
        { id: 'v1', platilloId: 'p1', nombre: 'Jarra', precio: 1234.5, sku: null, activa: true },
        { id: 'v2', platilloId: 'p1', nombre: 'Vaso', precio: 25, sku: 'AGU-V', activa: true },
      ];
    } else if (url.pathname.endsWith('/sucursales')) {
      status = 200;
      cuerpo = [];
    }
    return new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } });
  });
}

describe('VariantesPagina', () => {
  beforeEach(() => {
    guardarSesion({
      token: 't',
      expiraEn: new Date(Date.now() + 3_600_000).toISOString(),
      nombreUsuario: 'ana',
      rol: 'administrador_general',
      slug: 'la-esquina',
    });
    simularApi();
  });

  afterEach(() => {
    borrarSesion();
    vi.restoreAllMocks();
  });

  it('007/RF-16: muestra los precios con formato de pesos', async () => {
    montar();

    expect(await screen.findByRole('heading', { level: 1, name: 'Variantes de Agua de horchata' })).toBeInTheDocument();
    expect(await screen.findByRole('cell', { name: '$1,234.50' })).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: '$25.00' })).toBeInTheDocument();
    expect(screen.queryByText('Este platillo no tiene variantes activas: no se muestra a los clientes.')).not.toBeInTheDocument();
  });
});
