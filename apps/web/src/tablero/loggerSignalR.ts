import { LogLevel, type ILogger } from '@microsoft/signalr';

/** Quita el valor de `access_token=...` (el JWT viaja en la query del WebSocket) de un mensaje. */
export const redactarToken = (mensaje: string) => mensaje.replace(/access_token=[^&\s"']*/gi, 'access_token=[redactado]');

/**
 * Logger de SignalR (Art. 1.5): el cliente por defecto registra en `Information` la URL del WebSocket con el
 * JWT. Aquí sólo pasan Warning o más, y siempre sin el token.
 */
export function crearLoggerSignalR(salida: Pick<Console, 'warn' | 'error'> = console): ILogger {
  return {
    log(nivel, mensaje) {
      if (nivel < LogLevel.Warning) return;
      const texto = redactarToken(mensaje);
      if (nivel >= LogLevel.Error) salida.error(texto);
      else salida.warn(texto);
    },
  };
}
