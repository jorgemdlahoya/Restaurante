import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { OpcionesPagina } from './OpcionesPagina';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

const GUISOS = {
  id: 'g2',
  nombre: 'Guisos',
  minimo: 2,
  maximo: 2,
  esObligatorio: true,
  activo: true,
  platillosQueLoUsan: 0,
  opcionesActivas: 1,
  completo: false,
};

const TINGA = { id: 'o1', grupoId: 'g2', nombre: 'Tinga', precioExtra: 0, orden: 1, activa: true };
const HUEVO = { id: 'o2', grupoId: 'g2', nombre: 'Huevo', precioExtra: 10.5, orden: 2, activa: false };

function montar(grupoId: string) {
  const enrutador = createMemoryRouter(
    [
      {
        path: '/r/:slug',
        element: <Outlet context={IDENTIDAD} />,
        children: [{ path: 'menu/modificadores/:grupoId/opciones', element: <OpcionesPagina /> }],
      },
    ],
    { initialEntries: [`/r/la-esquina/menu/modificadores/${grupoId}/opciones`] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <RouterProvider router={enrutador} />
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

function simularApi(grupos: unknown[], opciones: unknown[]) {
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada) => {
    const url = new URL(String(entrada), 'http://localhost');
    let status = 404;
    let cuerpo: unknown = { status: 404, title: 'No encontrado', detail: 'Grupo no encontrado' };
    if (url.pathname.endsWith('/grupos-modificadores')) {
      status = 200;
      cuerpo = grupos;
    } else if (url.pathname.endsWith('/grupos-modificadores/g2/opciones')) {
      status = 200;
      cuerpo = opciones;
    } else if (url.pathname.endsWith('/sucursales')) {
      status = 200;
      cuerpo = [];
    }
    return new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } });
  });
}

describe('OpcionesPagina', () => {
  beforeEach(() => {
    guardarSesion({
      token: 't',
      expiraEn: new Date(Date.now() + 3_600_000).toISOString(),
      nombreUsuario: 'ana',
      rol: 'administrador_general',
      slug: 'la-esquina',
    });
  });

  afterEach(() => {
    borrarSesion();
    vi.restoreAllMocks();
  });

  it('011/RF-15: muestra la regla, el aviso de grupo incompleto y el costo con formato', async () => {
    simularApi([GUISOS], [TINGA, HUEVO]);
    montar('g2');

    expect(await screen.findByRole('heading', { level: 1, name: /Opciones de Guisos/ })).toHaveTextContent('Elige 2');
    expect(screen.getByRole('status')).toHaveTextContent(
      'Este grupo pide elegir 2 y sólo tiene 1 opción activa: no se muestra a los clientes.',
    );
    const filaTinga = (await screen.findByRole('cell', { name: 'Tinga' })).closest('tr')!;
    expect(within(filaTinga).getByText('Sin costo')).toBeInTheDocument();
    const filaHuevo = screen.getByRole('cell', { name: 'Huevo' }).closest('tr')!;
    expect(within(filaHuevo).getByText('$10.50')).toBeInTheDocument();
    expect(within(filaHuevo).getByText('Inactiva')).toBeInTheDocument();
    expect(within(filaHuevo).getByRole('button', { name: 'Activar' })).toBeInTheDocument();
  });

  it('011/RF-15: un grupo completo no muestra el aviso', async () => {
    simularApi([{ ...GUISOS, minimo: 1, opcionesActivas: 1, completo: true }], [TINGA]);
    montar('g2');

    expect(await screen.findByRole('cell', { name: 'Tinga' })).toBeInTheDocument();
    expect(screen.queryByText(/no se muestra a los clientes/)).not.toBeInTheDocument();
  });

  it('011/RF-18: un grupo que no existe muestra Grupo no encontrado y el enlace de vuelta', async () => {
    simularApi([GUISOS], []);
    montar('no-existe');

    expect(await screen.findByText('Grupo no encontrado')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Grupos de modificadores' })).toHaveAttribute(
      'href',
      '/r/la-esquina/menu/modificadores',
    );
  });
});
