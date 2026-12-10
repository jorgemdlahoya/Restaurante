import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { DialogoCobro } from './DialogoCobro';

describe('DialogoCobro', () => {
  it('017/RF-16: pregunta con el número y el total con formato de moneda', () => {
    render(<DialogoCobro numero={41} total={1234.5} onConfirmar={vi.fn()} onCancelar={vi.fn()} />);

    expect(screen.getByRole('dialog')).toHaveTextContent('¿Confirmas que cobraste el pedido #41 por $1,234.50?');
  });

  it('017/RF-16: Sí, cobrado confirma y Cancelar (o Escape) cancela', async () => {
    const onConfirmar = vi.fn();
    const onCancelar = vi.fn();
    render(<DialogoCobro numero={41} total={150} onConfirmar={onConfirmar} onCancelar={onCancelar} />);

    await userEvent.click(screen.getByRole('button', { name: 'Sí, cobrado' }));
    expect(onConfirmar).toHaveBeenCalledTimes(1);

    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    await userEvent.keyboard('{Escape}');
    expect(onCancelar).toHaveBeenCalledTimes(2);
  });
});
