// @vitest-environment node
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import configuracion from '../playwright.stack.config';
import cerrarSuite from './cerrarSuite';
import { ejecutorReal, limpiarDatosPrueba } from './limpiezaDatosPrueba';
import prepararSuite from './prepararSuite';

vi.mock('./limpiezaDatosPrueba', () => ({ limpiarDatosPrueba: vi.fn(), ejecutorReal: vi.fn() }));

const carpeta = path.dirname(fileURLToPath(import.meta.url));

// Playwright resuelve globalSetup/globalTeardown respecto de la carpeta de su configuración (apps/web).
const resolverDesdeConfiguracion = (ruta: unknown) => path.resolve(carpeta, '..', String(ruta));

const esperarUnaLimpieza = () => {
  expect(limpiarDatosPrueba).toHaveBeenCalledTimes(1);
  const [deps] = vi.mocked(limpiarDatosPrueba).mock.calls[0];
  expect(deps.ejecutar).toBe(ejecutorReal);
  expect(deps.entorno).toBe(process.env);
  expect(deps.avisar).toBe(console.warn);
};

describe('limpieza de la suite completa', () => {
  beforeEach(() => {
    vi.mocked(limpiarDatosPrueba).mockReset().mockResolvedValue(undefined);
  });

  it('034/RF-02: la suite completa limpia antes de la primera prueba', async () => {
    expect(resolverDesdeConfiguracion(configuracion.globalSetup)).toBe(path.join(carpeta, 'prepararSuite.ts'));

    await prepararSuite();

    esperarUnaLimpieza();
  });

  it('034/RF-01: la suite completa limpia al terminar', async () => {
    expect(resolverDesdeConfiguracion(configuracion.globalTeardown)).toBe(path.join(carpeta, 'cerrarSuite.ts'));

    await cerrarSuite();

    esperarUnaLimpieza();
  });

  it('034/RF-04: un fallo de la limpieza hace fallar el arranque y el cierre de la suite', async () => {
    const fallo = new Error('La limpieza de los datos de prueba falló: x');
    vi.mocked(limpiarDatosPrueba).mockRejectedValue(fallo);

    await expect(prepararSuite()).rejects.toBe(fallo);
    await expect(cerrarSuite()).rejects.toBe(fallo);
  });
});
