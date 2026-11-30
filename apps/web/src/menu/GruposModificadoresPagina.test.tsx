import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { GruposModificadoresPagina } from './GruposModificadoresPagina';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

const PICOSO = {
  id: 'g1',
  nombre: 'Picoso',
  minimo: 0,
  maximo: 1,
  esObligatorio: false,
  activo: true,
  platillosQueLoUsan: 1,
  opcionesActivas: 3,
  completo: true,
};

function montar() {
  const enrutador = createMemoryRouter(
    [
      {
        path: '/r/:slug',
        element: <Outlet context={IDENTIDAD} />,
        children: [{ path: 'menu/modificadores', element: <GruposModificadoresPagina /> }],
      },
    ],
    { initialEntries: ['/r/la-esquina/menu/modificadores'] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <RouterProvider router={enrutador} />
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

function simularApi(grupos: unknown[]) {
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada, init) => {
    const url = new URL(String(entrada), 'http://localhost');
    let status = 404;
    let cuerpo: unknown = { status: 404, title: 'No encontrado' };
    if (init?.method === 'DELETE') {
      status = 409;
      cuerpo = { status: 409, title: 'Conflicto', detail: 'El grupo está en uso: desvincúlalo primero o desactívalo' };
    } else if (url.pathname.endsWith('/grupos-modificadores')) {
      status = 200;
      cuerpo = grupos;
    } else if (url.pathname.endsWith('/sucursales')) {
      status = 200;
      cuerpo = [];
    }
    return new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } });
  });
}

describe('GruposModificadoresPagina', () => {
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

  it('009/RF-19: sin grupos se ve el aviso y no hay tabla', async () => {
    simularApi([]);
    montar();

    expect(await screen.findByText('Todavía no hay grupos de modificadores.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('009/RF-19: cada fila muestra regla, tipo, uso y estado', async () => {
    simularApi([PICOSO]);
    montar();

    const fila = (await screen.findAllByRole('row')).find((f) => f.textContent?.includes('Picoso'))!;
    expect(within(fila).getByRole('cell', { name: 'Hasta 1' })).toBeInTheDocument();
    expect(within(fila).getByRole('cell', { name: 'Opcional' })).toBeInTheDocument();
    expect(within(fila).getByRole('cell', { name: '1' })).toBeInTheDocument();
    expect(within(fila).getByText('Activo')).toBeInTheDocument();
  });

  it('009/RF-21: el 409 de un grupo en uso se muestra como aviso general', async () => {
    simularApi([PICOSO]);
    montar();

    const fila = (await screen.findAllByRole('row')).find((f) => f.textContent?.includes('Picoso'))!;
    await userEvent.click(within(fila).getByRole('button', { name: 'Eliminar' }));
    await userEvent.click(within(screen.getByRole('dialog', { name: '¿Eliminar Picoso?' })).getByRole('button', { name: 'Eliminar' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('El grupo está en uso: desvincúlalo primero o desactívalo');
  });
});
