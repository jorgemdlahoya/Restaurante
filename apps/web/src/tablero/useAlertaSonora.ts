import { useCallback, useEffect, useRef, useState } from 'react';

const CLAVE = 'tablero.sonido';

function leerActivado(): boolean {
  try {
    return sessionStorage.getItem(CLAVE) === '1';
  } catch {
    return false;
  }
}

function guardarActivado(activado: boolean) {
  try {
    if (activado) sessionStorage.setItem(CLAVE, '1');
    else sessionStorage.removeItem(CLAVE);
  } catch {
    // Almacenamiento bloqueado: el sonido sólo vale mientras la página siga abierta.
  }
}

/** Alerta sonora de pedidos nuevos (RF-22): desactivada por defecto; se recuerda en la pestaña. */
export function useAlertaSonora(): { activado: boolean; alternar: () => void; sonar: () => void } {
  const [activado, setActivado] = useState(leerActivado);
  const activadoRef = useRef(activado);
  activadoRef.current = activado;
  const contexto = useRef<AudioContext | null>(null);

  // El navegador sólo permite audio tras un gesto: el contexto se crea o reanuda al activar.
  const obtenerContexto = useCallback((): AudioContext | null => {
    try {
      if (!contexto.current) {
        if (typeof AudioContext === 'undefined') return null;
        contexto.current = new AudioContext();
      }
      if (contexto.current.state === 'suspended') void contexto.current.resume();
      return contexto.current;
    } catch {
      return null;
    }
  }, []);

  // Tras recargar con el sonido activado no hubo gesto: el contexto queda suspendido hasta el primer toque
  // o tecla, que lo crea y lo reanuda (RF-22).
  useEffect(() => {
    if (!activado) return;
    const alGesto = () => {
      obtenerContexto();
      quitar();
    };
    const quitar = () => {
      document.removeEventListener('pointerdown', alGesto);
      document.removeEventListener('keydown', alGesto);
    };
    document.addEventListener('pointerdown', alGesto);
    document.addEventListener('keydown', alGesto);
    return quitar;
  }, [activado, obtenerContexto]);

  const alternar = useCallback(() => {
    const nuevo = !activadoRef.current;
    activadoRef.current = nuevo;
    setActivado(nuevo);
    guardarActivado(nuevo);
    if (nuevo) obtenerContexto();
  }, [obtenerContexto]);

  const sonar = useCallback(() => {
    if (!activadoRef.current) return;
    const ctx = obtenerContexto();
    if (!ctx) return;
    try {
      // Dos tonos cortos consecutivos.
      [880, 1175].forEach((frecuencia, i) => {
        const inicio = ctx.currentTime + i * 0.2;
        const oscilador = ctx.createOscillator();
        const ganancia = ctx.createGain();
        oscilador.type = 'sine';
        oscilador.frequency.value = frecuencia;
        ganancia.gain.setValueAtTime(0.2, inicio);
        ganancia.gain.exponentialRampToValueAtTime(0.001, inicio + 0.15);
        oscilador.connect(ganancia);
        ganancia.connect(ctx.destination);
        oscilador.start(inicio);
        oscilador.stop(inicio + 0.15);
      });
    } catch {
      // Sin audio disponible: la alerta visual sigue funcionando.
    }
  }, [obtenerContexto]);

  return { activado, alternar, sonar };
}
