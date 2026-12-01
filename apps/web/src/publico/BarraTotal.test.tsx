import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { BarraTotal } from './BarraTotal';

describe('BarraTotal', () => {
  it('012/RF-12: total formateado y artículos en singular y plural', () => {
    const { rerender } = render(<BarraTotal totalCentavos={9999} articulos={3} puedeContinuar onContinuar={vi.fn()} />);
    expect(screen.getByText('Total a pagar')).toBeInTheDocument();
    expect(screen.getByText('$99.99')).toBeInTheDocument();
    expect(screen.getByText('3 artículos')).toBeInTheDocument();

    rerender(<BarraTotal totalCentavos={0} articulos={1} puedeContinuar onContinuar={vi.fn()} />);
    expect(screen.getByText('$0.00')).toBeInTheDocument();
    expect(screen.getByText('1 artículo')).toBeInTheDocument();
  });

  it('012/RF-13: habilitación de Continuar', async () => {
    const onContinuar = vi.fn();
    const { rerender } = render(
      <BarraTotal totalCentavos={0} articulos={0} puedeContinuar={false} onContinuar={onContinuar} />,
    );
    expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled();

    rerender(<BarraTotal totalCentavos={0} articulos={1} puedeContinuar onContinuar={onContinuar} />);
    await userEvent.click(screen.getByRole('button', { name: 'Continuar' }));
    expect(onContinuar).toHaveBeenCalledOnce();
  });
});
