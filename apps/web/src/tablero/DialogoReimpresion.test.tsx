import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { DialogoReimpresion } from './DialogoReimpresion';

function dibujar() {
  const onElegir = vi.fn();
  const onCerrar = vi.fn();
  render(<DialogoReimpresion onElegir={onElegir} onCerrar={onCerrar} />);
  return { onElegir, onCerrar };
}

describe('DialogoReimpresion', () => {
  it('030/RF-11: DialogoReimpresion muestra «¿Qué ticket reimprimir?» con Mostrador, Cocina y Cancelar; cada estación llama a onElegir con su valor y Cancelar llama a onCerrar sin onElegir', async () => {
    const { onElegir, onCerrar } = dibujar();
    const dialogo = screen.getByRole('dialog', { name: '¿Qué ticket reimprimir?' });
    expect(dialogo).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Mostrador' }));
    expect(onElegir).toHaveBeenLastCalledWith('Mostrador');
    await userEvent.click(screen.getByRole('button', { name: 'Cocina' }));
    expect(onElegir).toHaveBeenLastCalledWith('Cocina');
    expect(onElegir).toHaveBeenCalledTimes(2);

    onElegir.mockClear();
    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(onCerrar).toHaveBeenCalledTimes(1);
    expect(onElegir).not.toHaveBeenCalled();
  });

  it('030/RF-11: Escape cierra la pregunta sin elegir', async () => {
    const { onElegir, onCerrar } = dibujar();
    await userEvent.keyboard('{Escape}');
    expect(onCerrar).toHaveBeenCalledTimes(1);
    expect(onElegir).not.toHaveBeenCalled();
  });
});
