import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { EncabezadoMarca } from './EncabezadoMarca';
import { MarcoRestaurante } from './MarcoRestaurante';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: '/logos/la-esquina.png' };

function envolver(contenido: React.ReactNode) {
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <MemoryRouter initialEntries={['/r/la-esquina/inicio']}>{contenido}</MemoryRouter>
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

describe('MarcoRestaurante', () => {
  afterEach(() => {
    borrarSesion();
    vi.restoreAllMocks();
  });

  it('032/RF-01: con sesión, MarcoRestaurante muestra «Abrir menú» antes del logo', () => {
    guardarSesion({
      token: 't',
      expiraEn: new Date(Date.now() + 3_600_000).toISOString(),
      nombreUsuario: 'ana',
      rol: 'cajero',
      slug: 'la-esquina',
      sucursalActiva: 'centro',
    });
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response('[]', { status: 200, headers: { 'Content-Type': 'application/json' } }),
    );
    envolver(<MarcoRestaurante identidad={IDENTIDAD}>contenido</MarcoRestaurante>);

    const boton = screen.getByRole('button', { name: 'Abrir menú' });
    const logo = screen.getByRole('img', { name: 'Logo de La Esquina' });
    expect(boton.compareDocumentPosition(logo) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('032/RF-01: EncabezadoMarca sin la prop menu no muestra el botón', () => {
    envolver(<EncabezadoMarca identidad={IDENTIDAD} nombreUsuario="ana" onCerrarSesion={() => {}} />);
    expect(screen.queryByRole('button', { name: 'Abrir menú' })).not.toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Logo de La Esquina' })).toBeInTheDocument();
  });
});
