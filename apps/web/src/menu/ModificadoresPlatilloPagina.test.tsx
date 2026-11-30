import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { ModificadoresPlatilloPagina } from './ModificadoresPlatilloPagina';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

const PICOSO = { id: 'g1', nombre: 'Picoso', minimo: 0, maximo: 1, esObligatorio: false, activo: false, platillosQueLoUsan: 1, opcionesActivas: 1, completo: true };

function montar(platilloId = 'p1') {
  const enrutador = createMemoryRouter(
    [
      {
        path: '/r/:slug',
        element: <Outlet context={IDENTIDAD} />,
        children: [{ path: 'menu/platillos/:platilloId/modificadores', element: <ModificadoresPlatilloPagina /> }],
      },
    ],
    { initialEntries: [`/r/la-esquina/menu/platillos/${platilloId}/modificadores`] },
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
    let cuerpo: unknown = { status: 404, title: 'No encontrado', detail: 'Platillo no encontrado' };
    if (url.pathname.endsWith('/platillos/p1')) {
      status = 200;
      cuerpo = { id: 'p1', categoriaId: 'c1', categoriaNombre: 'Pozoles', nombre: 'Pozole', nombreCorto: null, descripcion: null, orden: 1, ingredientes: [], activo: true };
    } else if (url.pathname.endsWith('/platillos/p1/grupos-modificadores')) {
      status = 200;
      cuerpo = { platillo: [PICOSO], variantes: [{ varianteId: 'v1', nombre: 'Grande', grupos: [] }] };
    } else if (url.pathname.endsWith('/grupos-modificadores')) {
      status = 200;
      cuerpo = [PICOSO];
    } else if (url.pathname.endsWith('/sucursales')) {
      status = 200;
      cuerpo = [];
    }
    return new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } });
  });
}

describe('ModificadoresPlatilloPagina', () => {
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

  it('009/RF-22: muestra cada sección con sus grupos y marca los inactivos', async () => {
    montar();

    expect(await screen.findByRole('heading', { level: 1, name: 'Modificadores de Pozole' })).toBeInTheDocument();
    const platillo = await screen.findByRole('region', { name: 'Todo el platillo' });
    expect(within(platillo).getByText('Picoso')).toBeInTheDocument();
    expect(within(platillo).getByText('Inactivo')).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Grande' })).getByText('Sin grupos.')).toBeInTheDocument();
  });

  it('009/RF-24: un platillo que no existe muestra Platillo no encontrado', async () => {
    montar('no-existe');

    expect(await screen.findByRole('alert')).toHaveTextContent('Platillo no encontrado');
    expect(screen.getByRole('link', { name: 'Categorías' })).toHaveAttribute('href', '/r/la-esquina/menu/categorias');
  });
});
