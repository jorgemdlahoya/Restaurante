import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { DialogoCancelacion } from './DialogoCancelacion';

function dibujar(extra: { pagado?: boolean; enviando?: boolean } = {}) {
  const onConfirmar = vi.fn();
  const onVolver = vi.fn();
  render(
    <DialogoCancelacion
      numero={41}
      total={1234.5}
      pagado={extra.pagado ?? false}
      enviando={extra.enviando ?? false}
      onConfirmar={onConfirmar}
      onVolver={onVolver}
    />,
  );
  return { onConfirmar, onVolver, confirmar: () => screen.getByRole('button', { name: 'Sí, cancelar pedido' }) };
}

describe('DialogoCancelacion', () => {
  it('018/RF-02: título, cinco motivos en orden y el primero con el foco', () => {
    dibujar();

    expect(screen.getByRole('heading', { name: 'Cancelar el pedido #41' })).toBeInTheDocument();
    expect(screen.getAllByRole('radio').map((r) => r.closest('label')?.textContent)).toEqual([
      'Se agotó un ingrediente',
      'El cliente lo pidió',
      'Pedido duplicado',
      'La sucursal no puede atenderlo',
      'Otro',
    ]);
    expect(screen.getByRole('radio', { name: 'Se agotó un ingrediente' })).toHaveFocus();
  });

  it('018/RF-02: se habilita con un motivo de lista y lo confirma sin detalle', async () => {
    const { onConfirmar, confirmar } = dibujar();
    expect(confirmar()).toBeDisabled();

    await userEvent.click(screen.getByRole('radio', { name: 'Pedido duplicado' }));
    await userEvent.click(confirmar());

    expect(onConfirmar).toHaveBeenCalledWith('Duplicado', null);
  });

  it('018/RF-02: con Otro pide texto, lo recorta y lo limita a 200 caracteres', async () => {
    const { onConfirmar, confirmar } = dibujar();
    expect(screen.queryByRole('textbox', { name: 'Escribe el motivo' })).toBeNull();

    await userEvent.click(screen.getByRole('radio', { name: 'Otro' }));
    const texto = screen.getByRole('textbox', { name: 'Escribe el motivo' });
    expect(texto).toHaveAttribute('maxLength', '200');
    expect(confirmar()).toBeDisabled();

    await userEvent.type(texto, '   ');
    expect(confirmar()).toBeDisabled();

    await userEvent.type(texto, 'Se fue la luz  ');
    await userEvent.click(confirmar());
    expect(onConfirmar).toHaveBeenCalledWith('Otro', 'Se fue la luz');
  });

  it('018/RF-03: con el pedido pagado avisa de la devolución con el total; sin pagar no', () => {
    const { unmount } = render(
      <DialogoCancelacion numero={41} total={1234.5} pagado enviando={false} onConfirmar={vi.fn()} onVolver={vi.fn()} />,
    );
    expect(screen.getByRole('dialog')).toHaveTextContent('⚠ Este pedido ya se cobró: devuelve $1,234.50 al cliente.');
    unmount();

    dibujar();
    expect(screen.getByRole('dialog')).not.toHaveTextContent('Este pedido ya se cobró');
  });

  it('018/RF-02: Volver o Escape vuelven sin confirmar', async () => {
    const { onConfirmar, onVolver } = dibujar();

    await userEvent.click(screen.getByRole('button', { name: 'Volver' }));
    await userEvent.keyboard('{Escape}');

    expect(onVolver).toHaveBeenCalledTimes(2);
    expect(onConfirmar).not.toHaveBeenCalled();
  });

  it('018/RNF-04: Tab y Shift+Tab se quedan dentro del diálogo', async () => {
    dibujar();
    const fuera = document.createElement('button');
    document.body.append(fuera);

    await userEvent.tab({ shift: true });
    expect(screen.getByRole('button', { name: 'Volver' })).toHaveFocus();

    await userEvent.tab();
    expect(screen.getByRole('radio', { name: 'Se agotó un ingrediente' })).toHaveFocus();
    expect(fuera).not.toHaveFocus();
    fuera.remove();
  });

  it('018/RNF-04: con un motivo no-primero marcado, Shift+Tab desde él va al último botón y Tab desde el último, a ese radio', async () => {
    dibujar();
    await userEvent.click(screen.getByRole('radio', { name: 'Pedido duplicado' }));
    screen.getByRole('radio', { name: 'Pedido duplicado' }).focus();

    await userEvent.tab({ shift: true });
    expect(screen.getByRole('button', { name: 'Sí, cancelar pedido' })).toHaveFocus();

    await userEvent.tab();
    expect(screen.getByRole('radio', { name: 'Pedido duplicado' })).toHaveFocus();
  });

  it('018/RNF-04: si el abridor está deshabilitado o desmontado, el foco va al encabezado y no a body', () => {
    const titulo = document.createElement('h1');
    document.body.append(titulo);
    const abridor = document.createElement('button');
    document.body.append(abridor);
    abridor.focus();
    const props = { numero: 41, total: 10, pagado: false, enviando: false, onConfirmar: vi.fn(), onVolver: vi.fn() };

    const a = render(<DialogoCancelacion {...props} />);
    abridor.disabled = true;
    a.unmount();
    expect(titulo).toHaveFocus();

    abridor.disabled = false;
    abridor.focus();
    const b = render(<DialogoCancelacion {...props} />);
    abridor.remove();
    b.unmount();
    expect(titulo).toHaveFocus();
    titulo.remove();
  });

  it('018/RNF-04: mientras se envía el foco queda en el diálogo, no en body', () => {
    const { rerender } = render(
      <DialogoCancelacion numero={41} total={10} pagado={false} enviando={false} onConfirmar={vi.fn()} onVolver={vi.fn()} />,
    );
    expect(screen.getByRole('radio', { name: 'Se agotó un ingrediente' })).toHaveFocus();

    rerender(
      <DialogoCancelacion numero={41} total={10} pagado={false} enviando onConfirmar={vi.fn()} onVolver={vi.fn()} />,
    );

    expect(screen.getByRole('dialog')).toHaveFocus();
  });

  it('018/RNF-04: al cerrar devuelve el foco al elemento que lo abrió; si ya no existe, no falla', () => {
    const abridor = document.createElement('button');
    document.body.append(abridor);
    abridor.focus();
    const props = { numero: 41, total: 10, pagado: false, enviando: false, onConfirmar: vi.fn(), onVolver: vi.fn() };

    const { unmount } = render(<DialogoCancelacion {...props} />);
    expect(abridor).not.toHaveFocus();
    unmount();
    expect(abridor).toHaveFocus();

    abridor.focus();
    const segundo = render(<DialogoCancelacion {...props} />);
    abridor.remove();
    expect(() => segundo.unmount()).not.toThrow();
  });

  it('018/RF-02: mientras se envía muestra Cancelando… y deshabilita los botones', () => {
    dibujar({ enviando: true });

    expect(screen.getByRole('button', { name: 'Cancelando…' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Volver' })).toBeDisabled();
  });
});
