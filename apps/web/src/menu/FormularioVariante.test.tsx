import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { respuestaJson, simularFetch } from '../restaurante/pruebasRestaurante';
import type { Variante } from './apiVariantes';
import { FormularioVariante } from './FormularioVariante';
import { MENSAJE_PRECIO } from './precio';

const variante: Variante = { id: 'v1', platilloId: 'p1', nombre: 'Grande', precio: 80, sku: 'POZ-G', activa: true };

function montar(v?: Variante) {
  const onGuardada = vi.fn();
  render(
    <FormularioVariante
      slugRestaurante="la-esquina"
      token="t"
      platilloId="p1"
      variante={v}
      onGuardada={onGuardada}
      onCancelar={vi.fn()}
    />,
  );
  return onGuardada;
}

afterEach(() => vi.unstubAllGlobals());

describe('FormularioVariante', () => {
  it('007/RF-17: el contador muestra N/24 al escribir el nombre', async () => {
    montar();
    expect(screen.getByRole('form', { name: 'Nueva variante' })).toBeInTheDocument();
    expect(screen.getByText('0/24')).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Nombre'), 'Chica');
    expect(screen.getByText('5/24')).toBeInTheDocument();
  });

  it('007/RF-17: el contador no cuenta los espacios de los extremos', async () => {
    montar();
    await userEvent.type(screen.getByLabelText('Nombre'), '  Jarra ');
    expect(screen.getByText('5/24')).toBeInTheDocument();
  });

  it.each(['', '1.005', '-1', 'abc'])('007/RF-17: un precio inválido se marca sin llamar a la API (%j)', async (precio) => {
    const espia = simularFetch(() => respuestaJson(201, {}));
    montar();
    await userEvent.type(screen.getByLabelText('Nombre'), 'Chica');
    if (precio) await userEvent.type(screen.getByLabelText('Precio'), precio);
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText(MENSAJE_PRECIO)).toBeInTheDocument();
    expect(screen.getByLabelText('Precio')).toBeInvalid();
    expect(espia).not.toHaveBeenCalled();
  });

  it.each([
    [400, 'One or more validation errors occurred.'],
    [409, 'Conflicto'],
  ])('007/RF-17: los errores %i del servidor se muestran junto a su campo', async (estado, titulo) => {
    simularFetch(() =>
      respuestaJson(estado, {
        title: titulo,
        errors: { nombre: ['Error de nombre'], precio: ['Error de precio'], sku: ['Error de SKU'] },
      }),
    );
    const onGuardada = montar(variante);
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText('Error de nombre')).toBeInTheDocument();
    expect(screen.getByText('Error de precio')).toBeInTheDocument();
    expect(screen.getByText('Error de SKU')).toBeInTheDocument();
    expect(screen.getByLabelText('Nombre')).toBeInvalid();
    expect(screen.getByLabelText('Precio')).toBeInvalid();
    expect(screen.getByLabelText('SKU (opcional)')).toBeInvalid();
    expect(onGuardada).not.toHaveBeenCalled();
  });

  it('007/RF-17: un 409 sin campos y un 403 se muestran como aviso general', async () => {
    simularFetch(() => respuestaJson(409, { title: 'Conflicto', detail: 'Algo chocó' }));
    montar(variante);
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Algo chocó');

    simularFetch(() => respuestaJson(403, { title: 'Acceso denegado', detail: 'Otro' }));
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    await vi.waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent(/^No tienes permiso para esta acción\.$/),
    );
  });

  it('007/RF-17: el alta envía POST con nombre recortado y precio numérico', async () => {
    const espia = simularFetch(() => respuestaJson(201, { ...variante, id: 'v2' }));
    const onGuardada = montar();
    await userEvent.type(screen.getByLabelText('Nombre'), '  Chica ');
    await userEvent.type(screen.getByLabelText('Precio'), '45.5');
    await userEvent.type(screen.getByLabelText('SKU (opcional)'), ' POZ-C ');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    await vi.waitFor(() => expect(onGuardada).toHaveBeenCalled());
    const [url, init] = espia.mock.calls[0];
    expect(String(url)).toBe('/api/r/la-esquina/platillos/p1/variantes');
    expect(init?.method).toBe('POST');
    expect(JSON.parse(String(init?.body))).toEqual({ nombre: 'Chica', precio: 45.5, sku: 'POZ-C' });
    expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer t');
  });

  it('007/RF-17: en edición envía PUT con SKU en blanco como null', async () => {
    const espia = simularFetch(() => respuestaJson(200, variante));
    const onGuardada = montar(variante);
    expect(screen.getByRole('form', { name: 'Editar Grande' })).toBeInTheDocument();
    expect(screen.getByText('6/24')).toBeInTheDocument();
    await userEvent.clear(screen.getByLabelText('SKU (opcional)'));
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    await vi.waitFor(() => expect(onGuardada).toHaveBeenCalled());
    const [url, init] = espia.mock.calls[0];
    expect(String(url)).toBe('/api/r/la-esquina/variantes/v1');
    expect(init?.method).toBe('PUT');
    expect(JSON.parse(String(init?.body))).toEqual({ nombre: 'Grande', precio: 80, sku: null });
  });
});
