import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { PedidoCocina } from './apiTablero';
import { TarjetaCocina } from './TarjetaCocina';

const CREADO = '2026-12-10T19:30:00Z'; // 13:30 en America/Mexico_City

function pedido(parcial: Partial<PedidoCocina> = {}): PedidoCocina {
  return {
    id: 'p41',
    numero: 41,
    canal: 'WhatsAppBot',
    estado: 'Confirmada',
    creadoEn: CREADO,
    lineas: [
      {
        cantidad: 2,
        nombrePlatillo: 'Pozole rojo',
        nombreVariante: 'Grande',
        opciones: [{ nombreGrupo: 'Salsa', nombreOpcion: 'Verde' }],
      },
    ],
    ...parcial,
  };
}

function dibujar(
  p: PedidoCocina,
  ahora = Date.parse(CREADO) + 12 * 60_000 + 30_000,
  extra: { error?: string; ocupado?: boolean; aviso?: string } = {},
) {
  const onAccion = vi.fn();
  const onReimprimir = vi.fn();
  render(
    <TarjetaCocina
      pedido={p}
      zonaHoraria="America/Mexico_City"
      ahora={ahora}
      ocupado={extra.ocupado ?? false}
      error={extra.error}
      aviso={extra.aviso}
      onAccion={onAccion}
      onReimprimir={onReimprimir}
    />,
  );
  return { onAccion, onReimprimir, tarjeta: screen.getByRole('article', { name: 'Pedido #41' }) };
}

describe('TarjetaCocina: reimpresión (030)', () => {
  it.each(['Confirmada', 'EnPreparacion'] as const)(
    '030/RF-17: Reimprimir en TarjetaCocina llama a onReimprimir sin mostrar ninguna pregunta (estado %s)',
    async (estado) => {
      const { onReimprimir, onAccion } = dibujar(pedido({ estado }));
      await userEvent.click(screen.getByRole('button', { name: 'Reimprimir' }));
      expect(onReimprimir).toHaveBeenCalledTimes(1);
      expect(onAccion).not.toHaveBeenCalled();
      expect(screen.queryByRole('dialog')).toBeNull();
      expect(screen.queryByText('¿Qué ticket reimprimir?')).toBeNull();
    },
  );

  it('030/RF-12: con aviso, la tarjeta muestra «Reimpresión enviada a Cocina» con role="status"', () => {
    const { tarjeta } = dibujar(pedido(), undefined, { aviso: 'Reimpresión enviada a Cocina' });
    const aviso = screen.getByRole('status');
    expect(aviso).toHaveTextContent('Reimpresión enviada a Cocina');
    expect(tarjeta).toContainElement(aviso);
  });

  it('030/RF-14: con ocupado, Reimprimir está desactivado', () => {
    dibujar(pedido(), undefined, { ocupado: true });
    expect(screen.getByRole('button', { name: 'Reimprimir' })).toBeDisabled();
  });
});

describe('TarjetaCocina', () => {
  it('017/RF-04: muestra número, hora en la zona de la sucursal, canal, minutos, estado, líneas y opciones', () => {
    const { tarjeta } = dibujar(pedido());

    expect(tarjeta).toHaveTextContent('#41');
    expect(tarjeta).toHaveTextContent('13:30');
    expect(tarjeta).toHaveTextContent('WhatsApp');
    expect(tarjeta).toHaveTextContent('hace 12 min');
    expect(tarjeta).toHaveTextContent('Nuevo');
    expect(tarjeta).toHaveTextContent('2 × Pozole rojo Grande');
    expect(tarjeta).toHaveTextContent('Salsa: Verde');
  });

  it('017/RF-04: los minutos avanzan con el reloj y nunca son negativos', () => {
    const { tarjeta } = dibujar(pedido({ canal: 'Web' }), Date.parse(CREADO) - 60_000);
    expect(tarjeta).toHaveTextContent('hace 0 min');
    expect(tarjeta).toHaveTextContent('Web');
  });

  it('017/RF-09: un pedido nuevo ofrece Iniciar preparación y avisa la acción', async () => {
    const { onAccion, tarjeta } = dibujar(pedido());

    await userEvent.click(screen.getByRole('button', { name: 'Iniciar preparación' }));

    expect(onAccion).toHaveBeenCalledWith('preparacion');
    expect(tarjeta).not.toHaveTextContent('Lista');
  });

  it('017/RF-09: un pedido en preparación ofrece Lista', async () => {
    const { onAccion, tarjeta } = dibujar(pedido({ estado: 'EnPreparacion' }));

    expect(tarjeta).toHaveTextContent('En preparación');
    await userEvent.click(screen.getByRole('button', { name: 'Lista' }));

    expect(onAccion).toHaveBeenCalledWith('lista');
  });

  it('017/RF-09: deshabilita el botón mientras espera y muestra el error en la tarjeta', () => {
    dibujar(pedido(), undefined, { ocupado: true, error: 'El pedido no se puede pasar de Nuevo a Lista para entregar' });

    expect(screen.getByRole('button', { name: 'Iniciar preparación' })).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('El pedido no se puede pasar de Nuevo a Lista para entregar');
  });
});
