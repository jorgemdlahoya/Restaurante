import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { respuestaJson, simularFetch } from '../restaurante/pruebasRestaurante';
import type { Opcion } from './apiOpciones';
import { FormularioOpcion, leerOrden, MENSAJE_COSTO_EXTRA, MENSAJE_ORDEN } from './FormularioOpcion';

const tinga: Opcion = { id: 'o1', grupoId: 'g2', nombre: 'Tinga', precioExtra: 0, orden: 1, activa: true };

function montar(opcion?: Opcion) {
  const onGuardada = vi.fn();
  render(
    <FormularioOpcion
      slugRestaurante="la-esquina"
      token="t"
      grupoId="g2"
      opcion={opcion}
      ordenSugerido={4}
      onGuardada={onGuardada}
      onCancelar={vi.fn()}
    />,
  );
  return onGuardada;
}

async function llenar(nombre: string, costo: string, orden: string) {
  await userEvent.clear(screen.getByLabelText('Nombre'));
  if (nombre) await userEvent.type(screen.getByLabelText('Nombre'), nombre);
  await userEvent.clear(screen.getByLabelText('Costo extra'));
  if (costo) await userEvent.type(screen.getByLabelText('Costo extra'), costo);
  await userEvent.clear(screen.getByLabelText('Orden'));
  if (orden) await userEvent.type(screen.getByLabelText('Orden'), orden);
  await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
}

afterEach(() => vi.unstubAllGlobals());

describe('FormularioOpcion', () => {
  it('011/RF-16: contador N/24', async () => {
    montar();
    expect(screen.getByRole('form', { name: 'Nueva opción' })).toBeInTheDocument();
    expect(screen.getByText('0/24')).toBeInTheDocument();
    expect(screen.getByLabelText('Orden')).toHaveValue('4');
    await userEvent.type(screen.getByLabelText('Nombre'), '  Huevo extra ');
    expect(screen.getByText('11/24')).toBeInTheDocument();
  });

  it.each([
    ['1.005', '1', 'precioExtra'],
    ['-1', '1', 'precioExtra'],
    ['100000', '1', 'precioExtra'],
    ['abc', '1', 'precioExtra'],
    ['', '1', 'precioExtra'],
    ['10.5', '0', 'orden'],
    ['10.5', '1.5', 'orden'],
    ['10.5', '', 'orden'],
  ])('011/RF-16: costo y orden inválidos no llaman a la API (costo %s, orden %s)', async (costo, orden, campo) => {
    const espia = simularFetch(() => respuestaJson(201, tinga));
    montar();
    await llenar('Huevo', costo, orden);
    expect(await screen.findByText(campo === 'orden' ? MENSAJE_ORDEN : MENSAJE_COSTO_EXTRA)).toBeInTheDocument();
    expect(espia).not.toHaveBeenCalled();
  });

  it('011/RF-16: envía el costo como número sin redondear', async () => {
    const espia = simularFetch(() => respuestaJson(201, { ...tinga, id: 'o2', nombre: 'Huevo', precioExtra: 10.5 }));
    const onGuardada = montar();
    await llenar(' Huevo ', '10.5', '2');
    expect(onGuardada).toHaveBeenCalled();
    const [url, init] = espia.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/r/la-esquina/grupos-modificadores/g2/opciones');
    expect(JSON.parse(String(init.body))).toEqual({ nombre: 'Huevo', precioExtra: 10.5, orden: 2 });
  });

  it('011/RF-16: errores 400 y 409 junto a su campo', async () => {
    simularFetch(() =>
      respuestaJson(409, { title: 'Conflicto', status: 409, errors: { nombre: ['Ya existe una opción con ese nombre en este grupo'] } }),
    );
    montar(tinga);
    expect(screen.getByRole('form', { name: 'Editar Tinga' })).toBeInTheDocument();
    await llenar('Huevo', '0', '1');
    expect(await screen.findByText('Ya existe una opción con ese nombre en este grupo')).toBeInTheDocument();

    simularFetch(() =>
      respuestaJson(400, { title: 'Error', status: 400, errors: { precioExtra: ['El costo extra no puede superar 99,999.99'] } }),
    );
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText('El costo extra no puede superar 99,999.99')).toBeInTheDocument();
  });

  it('011/RF-16: leerOrden acepta enteros desde 1', () => {
    expect(leerOrden(' 3 ')).toBe(3);
    expect(leerOrden('0')).toBeNull();
    expect(leerOrden('2.0')).toBeNull();
    expect(leerOrden('99999999999')).toBeNull();
  });
});
