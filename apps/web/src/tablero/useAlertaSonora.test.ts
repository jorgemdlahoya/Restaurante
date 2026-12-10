import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAlertaSonora } from './useAlertaSonora';

const osciladores: { start: ReturnType<typeof vi.fn> }[] = [];
const resume = vi.fn(async () => {});

beforeEach(() => {
  sessionStorage.clear();
  osciladores.length = 0;
  resume.mockClear();
  class AudioContextFalso {
    state = 'suspended';
    currentTime = 0;
    destination = {};
    resume = resume;
    createOscillator() {
      const o = { frequency: { value: 0 }, connect: vi.fn(), start: vi.fn(), stop: vi.fn(), type: '' };
      osciladores.push(o);
      return o;
    }
    createGain() {
      return { gain: { setValueAtTime: vi.fn(), exponentialRampToValueAtTime: vi.fn() }, connect: vi.fn() };
    }
  }
  vi.stubGlobal('AudioContext', AudioContextFalso);
});
afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

describe('useAlertaSonora', () => {
  it('017/RF-22: el sonido empieza desactivado, se alterna y se recuerda en sessionStorage', () => {
    const { result, unmount } = renderHook(() => useAlertaSonora());
    expect(result.current.activado).toBe(false);
    act(() => result.current.alternar());
    expect(result.current.activado).toBe(true);
    expect(sessionStorage.getItem('tablero.sonido')).toBe('1');
    expect(resume).toHaveBeenCalled();
    unmount();
    const otro = renderHook(() => useAlertaSonora());
    expect(otro.result.current.activado).toBe(true);
    act(() => otro.result.current.alternar());
    expect(otro.result.current.activado).toBe(false);
    expect(sessionStorage.getItem('tablero.sonido')).toBeNull();
  });

  it('017/RF-22: tras recargar con el sonido activado, el primer gesto reanuda el audio', () => {
    sessionStorage.setItem('tablero.sonido', '1');
    const { unmount } = renderHook(() => useAlertaSonora());
    expect(resume).not.toHaveBeenCalled();
    act(() => {
      document.dispatchEvent(new Event('pointerdown'));
    });
    expect(resume).toHaveBeenCalledTimes(1);
    // El oyente es de un solo uso.
    act(() => {
      document.dispatchEvent(new Event('keydown'));
    });
    expect(resume).toHaveBeenCalledTimes(1);
    unmount();
  });

  it('017/RF-22: el oyente del primer gesto se retira al desmontar', () => {
    sessionStorage.setItem('tablero.sonido', '1');
    const { unmount } = renderHook(() => useAlertaSonora());
    unmount();
    document.dispatchEvent(new Event('pointerdown'));
    expect(resume).not.toHaveBeenCalled();
  });

  it('017/RF-22: sonar no reproduce nada con el sonido desactivado', () => {
    const { result } = renderHook(() => useAlertaSonora());
    act(() => result.current.sonar());
    expect(osciladores).toHaveLength(0);
    act(() => result.current.alternar());
    act(() => result.current.sonar());
    expect(osciladores).toHaveLength(2);
    osciladores.forEach((o) => expect(o.start).toHaveBeenCalled());
  });

  it('017/RF-22: no falla si sessionStorage o AudioContext no están disponibles', () => {
    vi.stubGlobal('AudioContext', undefined);
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('bloqueado');
    });
    const { result } = renderHook(() => useAlertaSonora());
    expect(() => act(() => result.current.alternar())).not.toThrow();
    expect(() => act(() => result.current.sonar())).not.toThrow();
  });
});
