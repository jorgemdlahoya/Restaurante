import { LogLevel } from '@microsoft/signalr';
import { describe, expect, it, vi } from 'vitest';
import { crearLoggerSignalR } from './loggerSignalR';

describe('loggerSignalR', () => {
  it('017/RF-21: el logger de SignalR redacta el access_token y descarta Information', () => {
    const salida = { warn: vi.fn(), error: vi.fn() };
    const logger = crearLoggerSignalR(salida);
    logger.log(LogLevel.Information, 'WebSocket connected to wss://x/hub?id=1&access_token=eyJsecreto.abc.def.');
    logger.log(LogLevel.Debug, 'algo');
    expect(salida.warn).not.toHaveBeenCalled();
    expect(salida.error).not.toHaveBeenCalled();

    logger.log(LogLevel.Warning, 'fallo en wss://x/hub?access_token=eyJsecreto.abc.def&id=1');
    logger.log(LogLevel.Error, 'error en wss://x/hub?id=1&access_token=eyJsecreto.abc.def');
    expect(salida.warn).toHaveBeenCalledWith('fallo en wss://x/hub?access_token=[redactado]&id=1');
    expect(salida.error).toHaveBeenCalledWith('error en wss://x/hub?id=1&access_token=[redactado]');
  });
});
