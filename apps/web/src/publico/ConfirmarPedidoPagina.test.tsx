import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Outlet, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Identidad } from '../restaurante/api';
import type { SucursalDirectorio } from './api';
import type { PedidoPublico } from './apiPedidos';
import { ConfirmarPedidoPagina } from './ConfirmarPedidoPagina';

const identidad = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null } as unknown as Identidad;

const centro: SucursalDirectorio = {
  nombre: 'Centro',
  slug: 'centro',
  direccion: 'Av. Juárez 1',
  whatsApp: '+525512345678',
  abierta: true,
  aceptaPedidos: true,
  estado: 'Abierto',
};

const pedido: PedidoPublico = {
  numero: 7,
  estado: 'PendienteConfirmacion',
  total: 111.66,
  telefonoTerminacion: '5678',
  verificacion: {
    venceEn: new Date(Date.now() + 10 * 60_000).toISOString(),
    intentosRestantes: 3,
    reenviosRestantes: 3,
    ultimoEnvioFallido: false,
  },
};

const json = (cuerpo: unknown) =>
  new Response(JSON.stringify(cuerpo), { status: 200, headers: { 'Content-Type': 'application/json' } });

function montar() {
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={consultas}>
      <MemoryRouter initialEntries={['/r/la-esquina/s/centro/pedido/ped-1/confirmar']}>
        <Routes>
          <Route path="/r/:slug" element={<Outlet context={identidad} />}>
            <Route path="s/:sucursal/pedido/:pedido/confirmar" element={<ConfirmarPedidoPagina />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => (String(url).endsWith('/pedidos/ped-1') ? json(pedido) : json([centro]))),
  );
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('ConfirmarPedidoPagina', () => {
  it('016/RF-16: el campo Código es numérico con autocompletado de un solo uso', async () => {
    montar();

    const campo = await screen.findByRole('textbox', { name: 'Código' });
    expect(campo).toHaveAttribute('inputmode', 'numeric');
    expect(campo).toHaveAttribute('autocomplete', 'one-time-code');
    expect(campo).toHaveAttribute('maxlength', '4');
    expect(screen.getByText('Pedido #7 registrado')).toBeInTheDocument();
  });
});

describe('ConfirmarPedidoPagina: cancelación del cliente (018)', () => {
  const cancelado: PedidoPublico = { ...pedido, estado: 'Cancelada', verificacion: null };
  const problema = (status: number, detail: string) =>
    new Response(JSON.stringify({ status, title: 'Conflicto', detail }), {
      status,
      headers: { 'Content-Type': 'application/problem+json' },
    });

  /** Simula la API: `consultas` se sirven en orden (la última se repite) y `cancelacion` responde el POST. */
  function simular(consultas: PedidoPublico[], cancelacion: () => Response = () => json(cancelado)) {
    const cola = [...consultas];
    const llamadas: { url: string; metodo: string; autorizacion: string | null }[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        const metodo = init?.method ?? 'GET';
        llamadas.push({ url: String(url), metodo, autorizacion: new Headers(init?.headers).get('Authorization') });
        if (String(url).endsWith('/pedidos/ped-1/cancelacion')) return cancelacion();
        if (String(url).endsWith('/pedidos/ped-1')) return json(cola.length > 1 ? cola.shift() : cola[0]);
        return json([centro]);
      }),
    );
    return llamadas;
  }

  it('018/RF-14: con el pedido pendiente muestra Cancelar pedido y pide confirmación; Volver no envía nada', async () => {
    const llamadas = simular([pedido]);
    montar();

    await userEvent.click(await screen.findByRole('button', { name: 'Cancelar pedido' }));
    expect(screen.getByText('¿Seguro que quieres cancelar el pedido #7?')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Sí, cancelar' })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Volver' }));
    expect(screen.queryByText('¿Seguro que quieres cancelar el pedido #7?')).toBeNull();
    expect(screen.getByRole('button', { name: 'Cancelar pedido' })).toBeInTheDocument();
    expect(llamadas.filter((l) => l.metodo === 'POST')).toEqual([]);
  });

  it('018/RF-15: Sí, cancelar hace POST sin token y muestra Pedido #N cancelado sin código ni botones', async () => {
    const llamadas = simular([pedido]);
    montar();

    await userEvent.click(await screen.findByRole('button', { name: 'Cancelar pedido' }));
    await userEvent.click(screen.getByRole('button', { name: 'Sí, cancelar' }));

    expect(await screen.findByRole('heading', { name: 'Pedido #7 cancelado' })).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Código' })).toBeNull();
    expect(screen.queryByRole('button', { name: /Reenviar código/ })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Cancelar pedido' })).toBeNull();
    const post = llamadas.find((l) => l.metodo === 'POST');
    expect(post?.url).toMatch(/\/api\/r\/la-esquina\/s\/centro\/pedidos\/ped-1\/cancelacion$/);
    expect(post?.autorizacion).toBeNull();
  });

  it('018/RF-16: un 409 muestra el mensaje y vuelve a consultar el pedido para mostrar su estado real', async () => {
    const confirmado: PedidoPublico = { ...pedido, estado: 'Confirmada', verificacion: null };
    const llamadas = simular([pedido, confirmado], () => problema(409, 'Este pedido ya no se puede cancelar'));
    montar();

    await userEvent.click(await screen.findByRole('button', { name: 'Cancelar pedido' }));
    await userEvent.click(screen.getByRole('button', { name: 'Sí, cancelar' }));

    expect(await screen.findByRole('heading', { name: '¡Pedido #7 confirmado!' })).toBeInTheDocument();
    expect(llamadas.filter((l) => l.metodo === 'GET' && l.url.endsWith('/pedidos/ped-1')).length).toBe(2);
  });

  it('018/RF-17: un pedido cancelado muestra Pedido #N cancelado en vez de que ya no se puede confirmar', async () => {
    simular([cancelado]);
    montar();

    expect(await screen.findByRole('heading', { name: 'Pedido #7 cancelado' })).toBeInTheDocument();
    expect(screen.queryByText('Este pedido ya no se puede confirmar')).toBeNull();
    expect(screen.queryByRole('button', { name: 'Cancelar pedido' })).toBeNull();
  });
});
