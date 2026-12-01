import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ControlCantidad } from './ControlCantidad';

describe('ControlCantidad', () => {
  it('012/RF-11: botones con nombre accesible y límites', async () => {
    const onCambiar = vi.fn();
    const { rerender } = render(<ControlCantidad nombre="Agua" cantidad={0} onCambiar={onCambiar} />);

    expect(screen.getByRole('button', { name: 'Quitar uno de Agua' })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Agregar uno de Agua' }));
    expect(onCambiar).toHaveBeenLastCalledWith(1);

    rerender(<ControlCantidad nombre="Agua" cantidad={99} onCambiar={onCambiar} />);
    expect(screen.getByText('99')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Agregar uno de Agua' })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Quitar uno de Agua' }));
    expect(onCambiar).toHaveBeenLastCalledWith(98);
  });

  it('012/RF-09: deshabilitado no permite cambiar', () => {
    render(<ControlCantidad nombre="Agua" cantidad={2} deshabilitado onCambiar={vi.fn()} />);
    expect(screen.getByRole('button', { name: 'Quitar uno de Agua' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Agregar uno de Agua' })).toBeDisabled();
  });
});
