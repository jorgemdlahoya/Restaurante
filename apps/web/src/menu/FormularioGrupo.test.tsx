import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { respuestaJson, simularFetch } from '../restaurante/pruebasRestaurante';
import type { GrupoModificadores } from './apiModificadores';
import { FormularioGrupo } from './FormularioGrupo';

const picoso: GrupoModificadores = {
  id: 'g1',
  nombre: 'Picoso',
  minimo: 0,
  maximo: 1,
  esObligatorio: false,
  activo: true,
  platillosQueLoUsan: 1,
  opcionesActivas: 1,
  completo: true,
};

function montar(g?: GrupoModificadores) {
  const onGuardado = vi.fn();
  render(<FormularioGrupo slugRestaurante="la-esquina" token="t" grupo={g} onGuardado={onGuardado} onCancelar={vi.fn()} />);
  return onGuardado;
}

afterEach(() => vi.unstubAllGlobals());

describe('FormularioGrupo', () => {
  it('009/RF-20: contador N/24', async () => {
    montar();
    expect(screen.getByText('0/24')).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Nombre'), '  Salsas ');
    expect(screen.getByText('6/24')).toBeInTheDocument();
  });

  it('009/RF-20: el aviso va en singular con un platillo', () => {
    montar(picoso);
    expect(screen.getByRole('form', { name: 'Editar Picoso' })).toBeInTheDocument();
    expect(screen.getByText('Este grupo lo usa 1 platillo: el cambio aplica a todos.')).toBeInTheDocument();
  });

  it('009/RF-20: sin uso no hay aviso', () => {
    montar({ ...picoso, platillosQueLoUsan: 0 });
    expect(screen.queryByText(/el cambio aplica a todos/)).toBeNull();
  });

  it('009/RF-20: una regla inválida se marca sin llamar a la API', async () => {
    const espia = simularFetch(() => respuestaJson(201, {}));
    montar();
    await userEvent.type(screen.getByLabelText('Nombre'), 'Salsas');
    await userEvent.clear(screen.getByLabelText('Máximo'));
    await userEvent.type(screen.getByLabelText('Máximo'), '11');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText('El máximo debe estar entre 1 y 10')).toBeInTheDocument();
    expect(screen.getByLabelText('Máximo')).toBeInvalid();
    expect(espia).not.toHaveBeenCalled();
  });

  it('009/RF-20: muestra el 409 en nombre', async () => {
    simularFetch(() =>
      respuestaJson(409, { title: 'Conflicto', status: 409, errors: { nombre: ['Ya existe un grupo con ese nombre'] } }),
    );
    const onGuardado = montar();
    await userEvent.type(screen.getByLabelText('Nombre'), 'Picoso');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText('Ya existe un grupo con ese nombre')).toBeInTheDocument();
    expect(screen.getByLabelText('Nombre')).toBeInvalid();
    expect(onGuardado).not.toHaveBeenCalled();
  });

  it('009/RF-20: el alta envía nombre recortado y números', async () => {
    const espia = simularFetch(() => respuestaJson(201, { ...picoso, nombre: 'Salsas', platillosQueLoUsan: 0 }));
    const onGuardado = montar();
    await userEvent.type(screen.getByLabelText('Nombre'), ' Salsas ');
    await userEvent.clear(screen.getByLabelText('Mínimo'));
    await userEvent.type(screen.getByLabelText('Mínimo'), '1');
    await userEvent.clear(screen.getByLabelText('Máximo'));
    await userEvent.type(screen.getByLabelText('Máximo'), '3');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    await vi.waitFor(() => expect(onGuardado).toHaveBeenCalled());
    const [, init] = espia.mock.calls[0];
    expect(JSON.parse(String(init?.body))).toEqual({ nombre: 'Salsas', minimo: 1, maximo: 3 });
  });
});
