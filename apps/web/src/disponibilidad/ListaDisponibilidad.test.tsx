import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { Disponibilidad } from './api';
import { ListaDisponibilidad } from './ListaDisponibilidad';

const MENU: Disponibilidad = {
  categorias: [
    {
      id: 'c1',
      nombre: 'Pozoles',
      platillos: [
        {
          id: 'p1',
          nombre: 'Pozole rojo',
          agotado: false,
          variantes: [
            { id: 'v1', nombre: 'Grande', agotada: false },
            { id: 'v2', nombre: 'Chico', agotada: true },
          ],
        },
        { id: 'p2', nombre: 'Pozole verde', agotado: true, variantes: [{ id: 'v3', nombre: 'Grande', agotada: false }] },
      ],
    },
  ],
};

const fila = (nombre: string) => screen.getByRole('listitem', { name: nombre });

describe('ListaDisponibilidad', () => {
  it('010/RF-10: botón Agotado en lo disponible y Disponible en lo agotado', () => {
    render(<ListaDisponibilidad disponibilidad={MENU} puedeCambiar />);

    expect(within(fila('Pozole rojo')).getByRole('button', { name: 'Agotado' })).toBeInTheDocument();
    expect(within(fila('Pozole rojo · Chico')).getByRole('button', { name: 'Disponible' })).toBeInTheDocument();
    expect(within(fila('Pozole rojo · Chico')).getByText('Agotado', { selector: 'span' })).toBeInTheDocument();
    expect(within(fila('Pozole verde')).getByRole('button', { name: 'Disponible' })).toBeInTheDocument();
  });

  it('010/RF-10: las variantes de un platillo agotado no tienen botón', () => {
    render(<ListaDisponibilidad disponibilidad={MENU} puedeCambiar />);

    const variante = fila('Pozole verde · Grande');
    expect(within(variante).getByText('Agotado por el platillo')).toBeInTheDocument();
    expect(within(variante).queryByRole('button')).toBeNull();
  });

  it('010/RF-13: sin permiso no hay botones', () => {
    render(<ListaDisponibilidad disponibilidad={MENU} puedeCambiar={false} />);

    expect(screen.queryAllByRole('button')).toHaveLength(0);
    expect(within(fila('Pozole verde')).getByText('Agotado')).toBeInTheDocument();
  });

  it('010/RF-11: al pulsar llama con el valor contrario', async () => {
    const onCambiarPlatillo = vi.fn();
    const onCambiarVariante = vi.fn();
    render(
      <ListaDisponibilidad
        disponibilidad={MENU}
        puedeCambiar
        onCambiarPlatillo={onCambiarPlatillo}
        onCambiarVariante={onCambiarVariante}
      />,
    );

    await userEvent.click(within(fila('Pozole rojo')).getByRole('button', { name: 'Agotado' }));
    await userEvent.click(within(fila('Pozole verde')).getByRole('button', { name: 'Disponible' }));
    await userEvent.click(within(fila('Pozole rojo · Chico')).getByRole('button', { name: 'Disponible' }));

    expect(onCambiarPlatillo.mock.calls.map(([p, agotado]) => [p.id, agotado])).toEqual([
      ['p1', true],
      ['p2', false],
    ]);
    expect(onCambiarVariante).toHaveBeenCalledWith(expect.objectContaining({ id: 'v2' }), false);
  });

  it('010/RF-10: sin categorías se ve el aviso', () => {
    render(<ListaDisponibilidad disponibilidad={{ categorias: [] }} puedeCambiar />);

    expect(screen.getByText('No hay platillos a la venta en esta sucursal.')).toBeInTheDocument();
  });
});
