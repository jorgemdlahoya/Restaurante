import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { AgregarGrupo, gruposDisponibles } from './AgregarGrupo';
import type { GrupoModificadores, GruposDePlatillo } from './apiModificadores';

const g = (id: string, nombre: string): GrupoModificadores => ({
  id,
  nombre,
  minimo: 0,
  maximo: 1,
  esObligatorio: false,
  activo: true,
  platillosQueLoUsan: 0,
  opcionesActivas: 1,
  completo: true,
});

const PICOSO = g('g1', 'Picoso');
const GUISOS = g('g2', 'Guisos');
const SALSAS = g('g3', 'Salsas');
const CATALOGO = [GUISOS, PICOSO, SALSAS];

const VINCULADOS: GruposDePlatillo = {
  platillo: [PICOSO],
  variantes: [
    { varianteId: 'v1', nombre: 'Grande', grupos: [] },
    { varianteId: 'v2', nombre: 'Chica', grupos: [GUISOS] },
  ],
};

function nombresDe(select: HTMLElement) {
  return within(select)
    .queryAllByRole('option')
    .map((o) => o.textContent);
}

describe('AgregarGrupo', () => {
  it('009/RF-23: filtra los grupos por destino', () => {
    expect(gruposDisponibles(CATALOGO, VINCULADOS, 'platillo').map((x) => x.nombre)).toEqual(['Guisos', 'Salsas']);
    expect(gruposDisponibles(CATALOGO, VINCULADOS, 'v2').map((x) => x.nombre)).toEqual(['Salsas']);
  });

  it('009/RF-23: en una variante no ofrece los grupos del platillo', async () => {
    render(<AgregarGrupo grupos={CATALOGO} gruposDePlatillo={VINCULADOS} onVincular={vi.fn()} />);
    await userEvent.selectOptions(screen.getByLabelText('Aplicar a'), 'v1');
    expect(nombresDe(screen.getByLabelText('Grupo'))).toEqual(['Guisos', 'Salsas']);
  });

  it('009/RF-23: envía el destino y el grupo elegidos', async () => {
    const onVincular = vi.fn();
    render(<AgregarGrupo grupos={CATALOGO} gruposDePlatillo={VINCULADOS} onVincular={onVincular} />);
    await userEvent.selectOptions(screen.getByLabelText('Aplicar a'), 'v1');
    await userEvent.selectOptions(screen.getByLabelText('Grupo'), 'g3');
    await userEvent.click(screen.getByRole('button', { name: 'Agregar grupo' }));
    expect(onVincular).toHaveBeenCalledWith({ tipo: 'variante', varianteId: 'v1' }, 'g3');

    await userEvent.selectOptions(screen.getByLabelText('Aplicar a'), 'platillo');
    await userEvent.click(screen.getByRole('button', { name: 'Agregar grupo' }));
    expect(onVincular).toHaveBeenLastCalledWith({ tipo: 'platillo' }, 'g3');
  });

  it('009/RF-23: sin grupos disponibles el botón queda deshabilitado', async () => {
    render(<AgregarGrupo grupos={[PICOSO]} gruposDePlatillo={VINCULADOS} onVincular={vi.fn()} />);
    expect(screen.getByRole('button', { name: 'Agregar grupo' })).toBeDisabled();
  });
});
