// @vitest-environment node
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { describe, expect, it, vi } from 'vitest';
import { ejecutorReal, limpiarDatosPrueba, RAIZ_REPOSITORIO, type Ejecutor } from './limpiezaDatosPrueba';

const leerScript = () =>
  readFileSync(path.join(RAIZ_REPOSITORIO, 'scripts/limpiar_datos_prueba.sql'), 'utf8');

const simular = (codigo = 0, salidaError = '') =>
  vi.fn<Ejecutor>(async () => ({ codigo, salidaError }));

describe('limpiarDatosPrueba', () => {
  it('034/RF-01: ejecuta el script de limpieza con accion=COMMIT en el servicio db', async () => {
    const ejecutar = simular();

    await limpiarDatosPrueba({ ejecutar, entorno: {} });

    expect(ejecutar).toHaveBeenCalledTimes(1);
    const [comando, argumentos, opciones] = ejecutar.mock.calls[0];
    expect(comando).toBe('docker');
    expect(argumentos).toEqual(['compose', 'exec', '-T', 'db', 'sh', '-c', expect.any(String)]);
    expect(argumentos[6]).toContain('psql -v ON_ERROR_STOP=1 -v accion=COMMIT');
    expect(argumentos[6]).toContain('-U "$POSTGRES_USER" -d "$POSTGRES_DB"');
    expect(opciones.cwd).toBe(RAIZ_REPOSITORIO);
    expect(existsSync(path.join(opciones.cwd, 'docker-compose.yml'))).toBe(true);
    expect(opciones.entrada).toBe(leerScript());
  });

  it('034/RF-03: un patrón más estrecho se pasa al script como variable patron', async () => {
    const ejecutar = simular();

    await limpiarDatosPrueba({ ejecutar, entorno: {}, patron: 'e2e-limp-1%' });
    await limpiarDatosPrueba({ ejecutar, entorno: {}, patron: "e2e-o'x%" });
    await limpiarDatosPrueba({ ejecutar, entorno: {} });

    expect(ejecutar.mock.calls[0][1][6]).toContain("-v patron='e2e-limp-1%'");
    expect(ejecutar.mock.calls[1][1][6]).toContain("-v patron='e2e-o'\\''x%'");
    expect(ejecutar.mock.calls[2][1][6]).not.toContain('-v patron');
  });

  it('034/RF-03: el script sólo selecciona slugs e2e- aunque el patrón sea más amplio', () => {
    const script = leerScript();

    expect(script).toContain("slug LIKE 'e2e-%' AND slug LIKE :'patron'");
    expect(script).toContain("slug <> 'rinconsitocdmx'");
  });

  it('034/RF-04: si el comando termina con error, falla con «La limpieza de los datos de prueba falló»', async () => {
    const promesa = limpiarDatosPrueba({ ejecutar: simular(3, 'ERROR: x'), entorno: {} });

    await expect(promesa).rejects.toThrow(/^La limpieza de los datos de prueba falló: .*ERROR: x/);
  });

  it('034/RF-04: si el proceso no arranca, falla con el mismo mensaje', async () => {
    const ejecutar = vi.fn<Ejecutor>(async () => {
      throw new Error('spawn docker ENOENT');
    });

    await expect(limpiarDatosPrueba({ ejecutar, entorno: {} })).rejects.toThrow(
      /^La limpieza de los datos de prueba falló: spawn docker ENOENT/,
    );
  });

  it('034/RF-05: con E2E_LIMPIEZA=no no ejecuta nada y avisa', async () => {
    const ejecutar = simular();
    const avisar = vi.fn();

    await limpiarDatosPrueba({ ejecutar, entorno: { E2E_LIMPIEZA: 'no' }, avisar });

    expect(ejecutar).not.toHaveBeenCalled();
    expect(avisar).toHaveBeenCalledWith('Limpieza de datos de prueba omitida (E2E_LIMPIEZA=no).');
  });
});

describe('ejecutorReal', () => {
  it('034/RF-01: el ejecutor real entrega la entrada por stdin y devuelve el código y la salida de error', async () => {
    const resultado = await ejecutorReal('sh', ['-c', 'cat >&2; exit 3'], {
      cwd: RAIZ_REPOSITORIO,
      entrada: 'hola',
    });

    expect(resultado).toEqual({ codigo: 3, salidaError: 'hola' });
  });

  it('034/RF-04: el ejecutor real rechaza si el proceso no arranca', async () => {
    await expect(
      ejecutorReal('comando-que-no-existe-034', [], { cwd: RAIZ_REPOSITORIO, entrada: '' }),
    ).rejects.toThrow('ENOENT');
  });
});
