import { render, screen } from '@testing-library/react';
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

function dibujar(p: Pedido, extra: { ocupado?: boolean; error?: string } = {}) {
  const onCobrar = vi.fn();
  const onEntregar = vi.fn();
  const onCancelar = vi.fn();
  render(
    <PedidoCaja
      pedido={p}
      zonaHoraria="America/Mexico_City"
      ocupado={extra.ocupado ?? false}
      error={extra.error}
      onCobrar={onCobrar}
      onEntregar={onEntregar}
      onCancelar={onCancelar}
    />,
  );
  return { onCobrar, onEntregar, onCancelar, articulo: screen.getByRole('article', { name: 'Pedido #41' }) };
}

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
