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
});
