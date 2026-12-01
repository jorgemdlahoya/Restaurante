import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import type { MenuPublico } from './apiMenu';
import { MenuSucursal } from './MenuSucursal';

const MENU: MenuPublico = {
  categorias: [
    {
      id: 'c1',
      nombre: 'Bebidas',
      platillos: [{ id: 'p1', nombre: 'Agua de jamaica', descripcion: 'Natural', tipo: 'simple', varianteId: 'v1', precio: 33.33 }],
    },
    {
      id: 'c2',
      nombre: 'Pozoles',
      platillos: [{ id: 'p2', nombre: 'Pozole', descripcion: null, tipo: 'configurable', precioDesde: 95, ingredientes: [], grupos: [], variantes: [] }],
    },
  ],
};

describe('MenuSucursal', () => {
  it('012/RF-06: tarjetas con nombre, descripción y precio', () => {
    render(<MenuSucursal menu={MENU} />);

    expect(screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent)).toEqual(['Bebidas', 'Pozoles']);
    const agua = screen.getByRole('article', { name: 'Agua de jamaica' });
    expect(within(agua).getByText('Natural')).toBeInTheDocument();
    expect(within(agua).getByText('$33.33')).toBeInTheDocument();
  });

  it('012/RF-07: configurable con Desde y el aviso, y sin hueco de controles', () => {
    render(<MenuSucursal menu={MENU} controles={(p) => <button type="button">control {p.nombre}</button>} />);

    const pozole = screen.getByRole('article', { name: 'Pozole' });
    expect(within(pozole).getByText('Desde $95.00')).toBeInTheDocument();
    expect(within(pozole).getByText('Pronto podrás elegirlo en línea')).toBeInTheDocument();
    expect(within(pozole).queryByRole('button')).toBeNull();
    expect(screen.getByRole('button', { name: 'control Agua de jamaica' })).toBeInTheDocument();
  });

  it('012/RF-08: menú sin categorías', () => {
    render(<MenuSucursal menu={{ categorias: [] }} />);
    expect(screen.getByText('Por ahora no hay platillos disponibles en esta sucursal.')).toBeInTheDocument();
  });
});
