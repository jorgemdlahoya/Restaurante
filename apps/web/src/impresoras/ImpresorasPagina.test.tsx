import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { borrarSesion, guardarSesion } from '../sesion/almacenSesion';
import { ProveedorSesion } from '../sesion/ProveedorSesion';
import { AVISO_CODIGO, ImpresorasPagina, textoBaja, textoRegenerar } from './ImpresorasPagina';

const IDENTIDAD = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };

type Impresora = { id: string; nombre: string; ancho: 58 | 80; estaciones: string[] };
type Peticion = { metodo: string; ruta: string; cuerpo: unknown };

function montar() {
  const enrutador = createMemoryRouter(
    [
      {
        path: '/r/:slug',
        element: <Outlet context={IDENTIDAD} />,
        children: [{ path: 'impresoras', element: <ImpresorasPagina /> }],
      },
    ],
    { initialEntries: ['/r/la-esquina/impresoras'] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorSesion>
        <RouterProvider router={enrutador} />
      </ProveedorSesion>
    </QueryClientProvider>,
  );
}

const respuesta = (status: number, cuerpo?: unknown) =>
  new Response(cuerpo === undefined ? null : JSON.stringify(cuerpo), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });

/**
 * API simulada: lista con estado, y `escritura` decide la respuesta de cada POST/PUT/DELETE (por defecto, éxito con
 * el código "codigo-1"). Registra las peticiones de escritura.
 */
function simularApi(lista: Impresora[], escritura?: (p: Peticion) => Response | undefined) {
  const peticiones: Peticion[] = [];
  vi.spyOn(globalThis, 'fetch').mockImplementation(async (entrada, init) => {
    const url = new URL(String(entrada), 'http://localhost');
    const metodo = init?.method ?? 'GET';
    if (url.pathname.endsWith('/mi-sesion')) {
      return respuesta(200, { nombreUsuario: 'ana', rol: 'administrador_sucursal', sucursales: [{ slug: 'centro', nombre: 'Centro' }] });
    }
    const ruta = url.pathname.split('/s/centro/')[1];
    if (metodo === 'GET' && ruta === 'impresoras') return respuesta(200, lista);
    const cuerpo = init?.body ? JSON.parse(String(init.body)) : null;
    const peticion = { metodo, ruta, cuerpo };
    peticiones.push(peticion);
    const propia = escritura?.(peticion);
    if (propia) return propia;
    if (metodo === 'POST' && ruta === 'impresoras') {
      const nueva = { id: 'i9', ...cuerpo };
      lista.push(nueva);
      return respuesta(201, { ...nueva, codigoVinculacion: 'codigo-1' });
    }
    const id = ruta.split('/')[1];
    const impresora = lista.find((i) => i.id === id)!;
    if (metodo === 'POST') return respuesta(200, { ...impresora, codigoVinculacion: 'codigo-1' });
    if (metodo === 'PUT') {
      Object.assign(impresora, cuerpo);
      return respuesta(200, impresora);
    }
    lista.splice(lista.indexOf(impresora), 1);
    return respuesta(204);
  });
  return peticiones;
}

const fila = (nombre: string) => screen.findByRole('listitem', { name: nombre });

describe('ImpresorasPagina', () => {
  beforeEach(() => {
    guardarSesion({
      token: 't',
      expiraEn: new Date(Date.now() + 3_600_000).toISOString(),
      nombreUsuario: 'ana',
      rol: 'administrador_sucursal',
      slug: 'la-esquina',
      sucursalActiva: 'centro',
    });
  });

  afterEach(() => {
    borrarSesion();
    vi.restoreAllMocks();
  });

  it('021/RF-09: lista las impresoras con ancho y estaciones', async () => {
    simularApi([
      { id: 'i1', nombre: 'Teléfono cocina', ancho: 80, estaciones: ['Cocina'] },
      { id: 'i2', nombre: 'Teléfono mostrador', ancho: 58, estaciones: ['Mostrador', 'Cocina'] },
    ]);
    montar();

    expect(await fila('Teléfono cocina')).toHaveTextContent('80 mm · Cocina');
    expect(await fila('Teléfono mostrador')).toHaveTextContent('58 mm · Mostrador y Cocina');
    expect(screen.getByText('Sucursal: Centro')).toBeInTheDocument();
  });

  it('021/RF-09: sin impresoras muestra el aviso', async () => {
    simularApi([]);
    montar();

    expect(
      await screen.findByText('Esta sucursal no tiene impresoras. Agrega el teléfono que imprimirá los tickets.'),
    ).toBeInTheDocument();
  });

  it('021/RF-09: el alta llega con 58 mm y ambas estaciones y muestra el código con el aviso y Copiar', async () => {
    const usuario = userEvent.setup();
    const escribir = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: escribir }, configurable: true });
    const peticiones = simularApi([]);
    montar();

    await usuario.click(await screen.findByRole('button', { name: 'Agregar impresora' }));
    expect(screen.getByRole('radio', { name: '58 mm' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Mostrador' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Cocina' })).toBeChecked();
    await usuario.type(screen.getByLabelText('Nombre'), '  Teléfono caja  ');
    await usuario.click(screen.getByRole('button', { name: 'Guardar' }));

    const dialogo = await screen.findByRole('dialog', { name: 'Código de vinculación' });
    expect(dialogo).toHaveTextContent('codigo-1');
    expect(dialogo).toHaveTextContent(AVISO_CODIGO);
    await usuario.click(within(dialogo).getByRole('button', { name: 'Copiar' }));
    expect(escribir).toHaveBeenCalledWith('codigo-1');
    expect(peticiones[0]).toEqual({
      metodo: 'POST',
      ruta: 'impresoras',
      cuerpo: { nombre: 'Teléfono caja', ancho: 58, estaciones: ['Mostrador', 'Cocina'] },
    });

    await usuario.click(within(dialogo).getByRole('button', { name: 'Listo' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByText('codigo-1')).not.toBeInTheDocument();
  });

  it('021/RF-09: sin estaciones no envía y pide elegir una', async () => {
    const usuario = userEvent.setup();
    const peticiones = simularApi([]);
    montar();

    await usuario.click(await screen.findByRole('button', { name: 'Agregar impresora' }));
    await usuario.type(screen.getByLabelText('Nombre'), 'Teléfono');
    await usuario.click(screen.getByRole('checkbox', { name: 'Mostrador' }));
    await usuario.click(screen.getByRole('checkbox', { name: 'Cocina' }));
    await usuario.click(screen.getByRole('button', { name: 'Guardar' }));

    expect(screen.getByText('Elige al menos una estación.')).toBeInTheDocument();
    expect(peticiones).toHaveLength(0);
  });

  it('021/RF-09: el 409 aparece junto al nombre y el 400 por campo', async () => {
    const usuario = userEvent.setup();
    let intento = 0;
    simularApi([], () =>
      ++intento === 1
        ? respuesta(409, { status: 409, title: 'Conflicto', detail: 'Ya existe una impresora con ese nombre en la sucursal.' })
        : respuesta(400, { status: 400, title: 'Datos inválidos', errors: { nombre: ['El nombre es obligatorio.'] } }),
    );
    montar();

    await usuario.click(await screen.findByRole('button', { name: 'Agregar impresora' }));
    await usuario.type(screen.getByLabelText('Nombre'), 'Teléfono cocina');
    await usuario.click(screen.getByRole('button', { name: 'Guardar' }));

    expect(await screen.findByText('Ya existe una impresora con ese nombre en la sucursal.')).toBeInTheDocument();
    expect(screen.getByLabelText('Nombre')).toHaveAttribute('aria-invalid', 'true');

    await usuario.click(screen.getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText('El nombre es obligatorio.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('021/RF-09: editar envía los datos nuevos y no muestra código', async () => {
    const usuario = userEvent.setup();
    const peticiones = simularApi([{ id: 'i1', nombre: 'Teléfono cocina', ancho: 58, estaciones: ['Mostrador', 'Cocina'] }]);
    montar();

    await usuario.click(within(await fila('Teléfono cocina')).getByRole('button', { name: 'Editar' }));
    expect(screen.getByLabelText('Nombre')).toHaveValue('Teléfono cocina');
    await usuario.click(screen.getByRole('radio', { name: '80 mm' }));
    await usuario.click(screen.getByRole('checkbox', { name: 'Mostrador' }));
    await usuario.click(screen.getByRole('button', { name: 'Guardar' }));

    expect(await fila('Teléfono cocina')).toHaveTextContent('80 mm · Cocina');
    expect(peticiones[0]).toEqual({
      metodo: 'PUT',
      ruta: 'impresoras/i1',
      cuerpo: { nombre: 'Teléfono cocina', ancho: 80, estaciones: ['Cocina'] },
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('021/RF-09: regenerar pide confirmación con el texto exacto y muestra el código nuevo', async () => {
    const usuario = userEvent.setup();
    const peticiones = simularApi([{ id: 'i1', nombre: 'Teléfono cocina', ancho: 58, estaciones: ['Cocina'] }]);
    montar();

    await usuario.click(within(await fila('Teléfono cocina')).getByRole('button', { name: 'Regenerar código' }));
    const confirmacion = screen.getByRole('alertdialog');
    expect(confirmacion).toHaveTextContent(textoRegenerar('Teléfono cocina'));
    expect(textoRegenerar('Teléfono cocina')).toBe(
      '¿Regenerar el código de Teléfono cocina? El teléfono dejará de imprimir hasta que captures el nuevo.',
    );
    await usuario.click(within(confirmacion).getByRole('button', { name: 'Regenerar' }));

    expect(await screen.findByRole('dialog', { name: 'Código de vinculación' })).toHaveTextContent('codigo-1');
    expect(peticiones[0]).toMatchObject({ metodo: 'POST', ruta: 'impresoras/i1/codigo' });
  });

  it('021/RF-09: dar de baja pide confirmación; cancelar no envía nada', async () => {
    const usuario = userEvent.setup();
    const peticiones = simularApi([{ id: 'i1', nombre: 'Teléfono cocina', ancho: 58, estaciones: ['Cocina'] }]);
    montar();

    await usuario.click(within(await fila('Teléfono cocina')).getByRole('button', { name: 'Dar de baja' }));
    expect(screen.getByRole('alertdialog')).toHaveTextContent(textoBaja('Teléfono cocina'));
    expect(textoBaja('Teléfono cocina')).toBe('¿Dar de baja Teléfono cocina? El teléfono dejará de imprimir.');
    await usuario.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancelar' }));
    expect(peticiones).toHaveLength(0);

    await usuario.click(within(await fila('Teléfono cocina')).getByRole('button', { name: 'Dar de baja' }));
    await usuario.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Dar de baja' }));

    expect(await screen.findByText('Esta sucursal no tiene impresoras. Agrega el teléfono que imprimirá los tickets.')).toBeInTheDocument();
    expect(peticiones[0]).toMatchObject({ metodo: 'DELETE', ruta: 'impresoras/i1' });
  });
});
