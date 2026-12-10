import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { SelectorSucursalTablero } from './SelectorSucursalTablero';

const CENTRO = { slug: 'centro', nombre: 'Centro' };
const NORTE = { slug: 'norte', nombre: 'Norte' };

describe('SelectorSucursalTablero', () => {
  it('017/RF-05: con varias sucursales muestra el selector y avisa la elegida', async () => {
    const onCambiar = vi.fn();
    render(<SelectorSucursalTablero sucursales={[CENTRO, NORTE]} valor="centro" onCambiar={onCambiar} />);

    const selector = screen.getByLabelText('Sucursal');
    expect(selector).toHaveValue('centro');
    await userEvent.selectOptions(selector, 'Norte');

    expect(onCambiar).toHaveBeenCalledWith('norte');
  });

  it('017/RF-05: con una sola sucursal no muestra selector', () => {
    render(<SelectorSucursalTablero sucursales={[CENTRO]} valor="centro" onCambiar={vi.fn()} />);

    expect(screen.queryByLabelText('Sucursal')).toBeNull();
  });
});
