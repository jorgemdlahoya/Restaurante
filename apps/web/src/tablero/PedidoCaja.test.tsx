import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { PedidoCaja as Pedido } from './apiTablero';
import { PedidoCaja } from './PedidoCaja';

function pedido(parcial: Partial<Pedido> = {}): Pedido {
  return {
    id: 'p41',
    numero: 41,
    canal: 'Web',
    estado: 'Confirmada',
    creadoEn: '2026-12-10T19:30:00Z',
    nombreCliente: 'Lucía Pérez',
    telefonoCliente: '5512345678',
    total: 1234.5,
    pagado: false,
    pagadoEn: null,
    avisoListaFallido: false,
    ...parcial,
  };
}

const ETIQUETA_VOCEAR = '⚠ No se pudo avisar por WhatsApp — vocear al cliente';

describe('020/RF-07: PedidoCaja muestra la etiqueta sólo con ListaParaEntrega y avisoListaFallido', () => {
  it('020/RF-07: lista y marcado muestra la etiqueta con role="status"', () => {
    const { articulo } = dibujar(pedido({ estado: 'ListaParaEntrega', avisoListaFallido: true }));
    const etiqueta = screen.getByRole('status');
    expect(etiqueta).toHaveTextContent(ETIQUETA_VOCEAR);
    expect(articulo).toContainElement(etiqueta);
  });

  it.each([
    ['ListaParaEntrega', false],
    ['EnPreparacion', true],
    ['Confirmada', true],
    ['Confirmada', false],
  ] as const)('020/RF-07: con estado %s y avisoListaFallido %s no muestra la etiqueta', (estado, avisoListaFallido) => {
    dibujar(pedido({ estado, avisoListaFallido }));
    expect(screen.queryByText(ETIQUETA_VOCEAR)).not.toBeInTheDocument();
  });
});

function dibujar(p: Pedido, extra: { ocupado?: boolean; error?: string; aviso?: string } = {}) {
  const onCobrar = vi.fn();
  const onEntregar = vi.fn();
  const onCancelar = vi.fn();
  const onReimprimir = vi.fn();
  render(
    <PedidoCaja
      pedido={p}
      zonaHoraria="America/Mexico_City"
      ocupado={extra.ocupado ?? false}
      error={extra.error}
      aviso={extra.aviso}
      onCobrar={onCobrar}
      onEntregar={onEntregar}
      onCancelar={onCancelar}
      onReimprimir={onReimprimir}
    />,
  );
  return { onCobrar, onEntregar, onCancelar, onReimprimir, articulo: screen.getByRole('article', { name: 'Pedido #41' }) };
}

describe('PedidoCaja: reimpresión (030)', () => {
  it.each(['Confirmada', 'EnPreparacion', 'ListaParaEntrega'] as const)(
    '030/RF-11: Reimprimir en PedidoCaja abre el diálogo y elegir Cocina llama a onReimprimir(\'Cocina\') (estado %s)',
    async (estado) => {
      const { onReimprimir } = dibujar(pedido({ estado }));
      await userEvent.click(screen.getByRole('button', { name: 'Reimprimir' }));
      const dialogo = screen.getByRole('dialog', { name: '¿Qué ticket reimprimir?' });
      expect(dialogo).toBeInTheDocument();

      await userEvent.click(screen.getByRole('button', { name: 'Cocina' }));
      expect(onReimprimir).toHaveBeenCalledWith('Cocina');
      expect(screen.queryByRole('dialog')).toBeNull();
    },
  );

  it('030/RF-11: Cancelar del diálogo lo cierra sin llamar a onReimprimir', async () => {
    const { onReimprimir } = dibujar(pedido());
    await userEvent.click(screen.getByRole('button', { name: 'Reimprimir' }));
    const dialogo = screen.getByRole('dialog');
    await userEvent.click(within(dialogo).getByRole('button', { name: 'Cancelar' }));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(onReimprimir).not.toHaveBeenCalled();
  });

  it('030/RF-12: con aviso, PedidoCaja muestra «Reimpresión enviada a Cocina» con role="status"', () => {
    const { articulo } = dibujar(pedido(), { aviso: 'Reimpresión enviada a Cocina' });
    const aviso = screen.getByRole('status');
    expect(aviso).toHaveTextContent('Reimpresión enviada a Cocina');
    expect(articulo).toContainElement(aviso);
  });

  it('030/RF-14: con ocupado, Reimprimir está desactivado', () => {
    dibujar(pedido(), { ocupado: true });
    expect(screen.getByRole('button', { name: 'Reimprimir' })).toBeDisabled();
  });

  // `ocupado` puede llegar en el mismo render que cierra el diálogo o en uno posterior (react-query avisa después).
  it.each(['en el mismo render', 'en un render posterior'])(
    '030/RF-14: al elegir estación y quedar ocupado %s, el foco pasa a la tarjeta y no cae en body',
    async (momento) => {
      const elemento = (ocupado: boolean, onReimprimir: () => void) => (
        <PedidoCaja
          pedido={pedido()}
          zonaHoraria="America/Mexico_City"
          ocupado={ocupado}
          onCobrar={vi.fn()}
          onEntregar={vi.fn()}
          onCancelar={vi.fn()}
          onReimprimir={onReimprimir}
        />
      );
      const ocupar = () => rerender(elemento(true, vi.fn()));
      const { rerender } = render(elemento(false, momento === 'en el mismo render' ? ocupar : vi.fn()));

      await userEvent.click(screen.getByRole('button', { name: 'Reimprimir' }));
      await userEvent.click(screen.getByRole('button', { name: 'Cocina' }));
      if (momento === 'en un render posterior') ocupar();

      expect(screen.getByRole('button', { name: 'Reimprimir' })).toBeDisabled();
      expect(document.activeElement).not.toBe(document.body);
      expect(document.activeElement).toBe(screen.getByRole('article', { name: 'Pedido #41' }));
    },
  );
});

describe('PedidoCaja', () => {
  it('017/RF-12: muestra número, hora, canal, cliente, teléfono, total con moneda, estado y Por cobrar', () => {
    const { articulo } = dibujar(pedido({ canal: 'WhatsAppBot' }));

    expect(articulo).toHaveTextContent('#41');
    expect(articulo).toHaveTextContent('13:30');
    expect(articulo).toHaveTextContent('WhatsApp');
    expect(articulo).toHaveTextContent('Lucía Pérez');
    expect(articulo).toHaveTextContent('5512345678');
    expect(articulo).toHaveTextContent('$1,234.50');
    expect(articulo).toHaveTextContent('Nuevo');
    expect(articulo).toHaveTextContent('Por cobrar');
  });

  it('017/RF-16: sin cobrar ofrece Pagado; cobrado muestra la marca Pagado sin botón', async () => {
    const { onCobrar } = dibujar(pedido());
    await userEvent.click(screen.getByRole('button', { name: 'Pagado' }));
    expect(onCobrar).toHaveBeenCalled();
  });

  it('017/RF-16: un pedido pagado no ofrece cobrar otra vez', () => {
    const { articulo } = dibujar(pedido({ pagado: true, pagadoEn: '2026-12-10T19:40:00Z' }));

    expect(articulo).toHaveTextContent('Pagado');
    expect(articulo).not.toHaveTextContent('Por cobrar');
    expect(screen.queryByRole('button', { name: 'Pagado' })).toBeNull();
  });

  it('017/RF-17: Entregada sólo aparece en un pedido lista y está deshabilitado sin cobrar', () => {
    dibujar(pedido({ estado: 'ListaParaEntrega' }));

    const boton = screen.getByRole('button', { name: 'Entregada' });
    expect(boton).toBeDisabled();
    expect(boton).toHaveAccessibleDescription('Cobra antes de entregar');
  });

  it('017/RF-17: en un pedido lista y pagado Entregada avisa la entrega', async () => {
    const { onEntregar } = dibujar(pedido({ estado: 'ListaParaEntrega', pagado: true, pagadoEn: '2026-12-10T19:40:00Z' }));

    await userEvent.click(screen.getByRole('button', { name: 'Entregada' }));

    expect(onEntregar).toHaveBeenCalled();
    expect(screen.queryByText('Cobra antes de entregar')).toBeNull();
  });

  it('017/RF-17: un pedido en preparación no ofrece Entregada; el error se muestra en el pedido', () => {
    dibujar(pedido({ estado: 'EnPreparacion' }), { error: 'Cobra el pedido antes de entregarlo' });

    expect(screen.queryByRole('button', { name: 'Entregada' })).toBeNull();
    expect(screen.getByRole('alert')).toHaveTextContent('Cobra el pedido antes de entregarlo');
  });

  it.each(['Confirmada', 'EnPreparacion'] as const)('018/RF-01: en %s muestra Cancelar y abre el diálogo', async (estado) => {
    const { onCancelar } = dibujar(pedido({ estado }));

    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(onCancelar).toHaveBeenCalledTimes(1);
  });

  it('018/RF-01: en Lista para entregar no muestra Cancelar', () => {
    dibujar(pedido({ estado: 'ListaParaEntrega' }));

    expect(screen.queryByRole('button', { name: 'Cancelar' })).toBeNull();
  });
});
