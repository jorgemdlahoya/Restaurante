import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { PlatilloPublico } from './apiMenu';
import { PanelElegir } from './PanelElegir';

type Configurable = Extract<PlatilloPublico, { tipo: 'configurable' }>;

const POZOLE: Configurable = {
  id: 'p1',
  nombre: 'Pozole',
  descripcion: null,
  tipo: 'configurable',
  precioDesde: 95,
  ingredientes: [],
  grupos: [
    {
      id: 'g-salsa',
      nombre: 'Salsa',
      minimo: 1,
      maximo: 1,
      esObligatorio: true,
      opciones: [
        { id: 'o-verde', nombre: 'Verde', precioExtra: 0 },
        { id: 'o-roja', nombre: 'Roja', precioExtra: 0 },
      ],
    },
    {
      id: 'g-guisos',
      nombre: 'Guisos',
      minimo: 2,
      maximo: 2,
      esObligatorio: true,
      opciones: [
        { id: 'o-tinga', nombre: 'Tinga', precioExtra: 0 },
        { id: 'o-papa', nombre: 'Papa', precioExtra: 0 },
        { id: 'o-rajas', nombre: 'Rajas', precioExtra: 5 },
      ],
    },
  ],
  variantes: [{ id: 'v1', nombre: 'Regular', precio: 95, grupos: [] }],
};

function montar(onAgregar = vi.fn()) {
  render(<PanelElegir platillo={POZOLE} abierta estadoSucursal="Abierto" onAgregar={onAgregar} onCerrar={vi.fn()} />);
  return onAgregar;
}

describe('PanelElegir', () => {
  it('013/RF-06: botones de opción frente a casillas', () => {
    montar();
    const salsa = screen.getByRole('group', { name: 'Salsa' });
    const guisos = screen.getByRole('group', { name: 'Guisos' });

    expect(within(salsa).getAllByRole('radio')).toHaveLength(2);
    expect(within(guisos).getAllByRole('checkbox')).toHaveLength(3);
    expect(within(guisos).getByText('Obligatorio · Elige 2', { exact: false })).toBeInTheDocument();
    expect(within(guisos).getByRole('checkbox', { name: /Rajas/ })).toHaveAccessibleName(/\+\$5\.00/);
  });

  it('013/RF-09: faltantes junto al grupo y agregar con la selección completa', async () => {
    const onAgregar = montar();
    const guisos = screen.getByRole('group', { name: 'Guisos' });
    const agregar = screen.getByRole('button', { name: 'Agregar al pedido' });

    expect(within(guisos).getByText(/Elige 2 más/)).toBeInTheDocument();
    expect(agregar).toBeDisabled();

    await userEvent.click(within(screen.getByRole('group', { name: 'Salsa' })).getByRole('radio', { name: /Roja/ }));
    await userEvent.click(within(guisos).getByRole('checkbox', { name: /Tinga/ }));
    expect(within(guisos).getByText(/Elige 1 más/)).toBeInTheDocument();
    await userEvent.click(within(guisos).getByRole('checkbox', { name: /Rajas/ }));
    expect(within(guisos).getByRole('checkbox', { name: /Papa/ })).toBeDisabled();
    expect(screen.getByText('$100.00')).toBeInTheDocument();

    await userEvent.click(agregar);
    expect(onAgregar).toHaveBeenCalledWith({ varianteId: 'v1', opcionIds: ['o-roja', 'o-tinga', 'o-rajas'], cantidad: 1 });
  });
});
