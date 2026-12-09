import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { LineaPedido } from './carrito';
import { FormularioPedido } from './FormularioPedido';

const TEXTO = 'Acepto el Aviso de Privacidad y autorizo recibir por WhatsApp mensajes relacionados con mi pedido.';

const lineas: LineaPedido[] = [
  {
    varianteId: 'v1',
    opcionIds: [],
    cantidad: 2,
    clave: 'v1|',
    platilloId: 'p1',
    nombre: 'Agua de jamaica',
    configuracion: '',
    precioUnitarioCentavos: 3333,
  },
];

let fetchSimulado: ReturnType<typeof vi.fn>;

beforeEach(() => {
  fetchSimulado = vi.fn();
  vi.stubGlobal('fetch', fetchSimulado);
});

afterEach(() => {
  vi.unstubAllGlobals();
});

function montar() {
  const props = {
    slug: 'la-esquina',
    sucursal: 'centro',
    lineas,
    textoConsentimiento: TEXTO,
    onRegistrado: vi.fn(),
    onCambios: vi.fn(),
    onError: vi.fn(),
  };
  render(<FormularioPedido {...props} />);
  return props;
}

describe('FormularioPedido', () => {
  it('015/RF-14: Enviar pedido exige la casilla', async () => {
    const props = montar();
    const usuario = userEvent.setup();

    await usuario.type(screen.getByRole('textbox', { name: 'Nombre completo' }), 'José Ñúñez');
    await usuario.type(screen.getByRole('textbox', { name: 'Número de WhatsApp' }), '55 1234 5678');
    const casilla = screen.getByRole('checkbox', { name: TEXTO });
    expect(casilla).not.toBeChecked();

    await usuario.click(screen.getByRole('button', { name: 'Enviar pedido' }));

    expect(casilla).toHaveAccessibleDescription('Debes aceptar el Aviso de Privacidad');
    expect(fetchSimulado).not.toHaveBeenCalled();
    expect(props.onRegistrado).not.toHaveBeenCalled();
  });

  it('015/RF-16: genera la clave aunque no exista crypto.randomUUID', async () => {
    // Contexto no seguro (HTTP fuera de localhost): crypto existe pero sin randomUUID.
    vi.stubGlobal('crypto', {
      getRandomValues: (a: Uint8Array) => {
        for (let i = 0; i < a.length; i++) a[i] = (i * 37 + 11) % 256;
        return a;
      },
    });
    fetchSimulado.mockResolvedValue(
      new Response(JSON.stringify({ id: 'p1', numero: 1, estado: 'PendienteConfirmacion', total: 66.66 }), {
        status: 201,
        headers: { 'Content-Type': 'application/json' },
      }),
    );
    const props = montar();
    const usuario = userEvent.setup();

    await usuario.type(screen.getByRole('textbox', { name: 'Nombre completo' }), 'José Ñúñez');
    await usuario.type(screen.getByRole('textbox', { name: 'Número de WhatsApp' }), '55 1234 5678');
    await usuario.click(screen.getByRole('checkbox', { name: TEXTO }));
    await usuario.click(screen.getByRole('button', { name: 'Enviar pedido' }));

    expect(props.onRegistrado).toHaveBeenCalled();
    const cuerpo = JSON.parse(fetchSimulado.mock.calls[0][1].body as string);
    expect(cuerpo.claveIdempotencia).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
  });
});
