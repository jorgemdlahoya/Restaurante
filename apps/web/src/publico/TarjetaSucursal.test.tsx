import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';
import { TarjetaSucursal } from './TarjetaSucursal';
import type { SucursalDirectorio } from './api';

const base: SucursalDirectorio = {
  nombre: 'Centro',
  slug: 'centro',
  direccion: 'Calle 1 #2',
  whatsApp: '+525512345678',
  abierta: true,
  aceptaPedidos: true,
  estado: 'Abierto',
};

function pintar(sucursal: SucursalDirectorio) {
  render(
    <MemoryRouter>
      <TarjetaSucursal slugRestaurante="demo" sucursal={sucursal} />
    </MemoryRouter>,
  );
}

describe('TarjetaSucursal', () => {
  it('008/RF-06: la tarjeta enlaza al WhatsApp en una pestaña nueva', () => {
    pintar(base);
    expect(screen.getByRole('heading', { level: 2, name: 'Centro' })).toBeInTheDocument();
    expect(screen.getByText('Calle 1 #2')).toBeInTheDocument();
    const enlace = screen.getByRole('link', { name: '+52 55 1234 5678' });
    expect(enlace).toHaveAttribute('href', 'https://wa.me/525512345678?text=Hola');
    expect(enlace).toHaveAttribute('target', '_blank');
    expect(enlace).toHaveAttribute('rel', 'noopener noreferrer');
  });

  it('008/RF-07: abierta, Pedir en línea lleva a la página de la sucursal', () => {
    pintar(base);
    expect(screen.getByText('Abierto')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Pedir en línea' })).toHaveAttribute('href', '/r/demo/s/centro');
  });

  it('008/RF-07: cerrada, el botón está deshabilitado y se ve el estado', () => {
    pintar({ ...base, abierta: false, estado: 'Cerrado · abre mañana a las 09:00' });
    expect(screen.getByText('Cerrado · abre mañana a las 09:00')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Pedir en línea' })).toBeDisabled();
    expect(screen.queryByRole('link', { name: 'Pedir en línea' })).toBeNull();
  });
});
