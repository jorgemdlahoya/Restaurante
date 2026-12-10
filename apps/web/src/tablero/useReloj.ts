import { useEffect, useState } from 'react';

/** Instante actual en ms, refrescado cada `intervaloMs` (los minutos de espera del tablero). */
export function useReloj(intervaloMs: number): number {
  const [ahora, setAhora] = useState(() => Date.now());
  useEffect(() => {
    const id = setInterval(() => setAhora(Date.now()), intervaloMs);
    return () => clearInterval(id);
  }, [intervaloMs]);
  return ahora;
}
