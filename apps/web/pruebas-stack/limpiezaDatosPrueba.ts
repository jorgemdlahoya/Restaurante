// 034: borra los restaurantes `e2e-` que crea la suite completa de Playwright.
// Qué se borra lo define sólo scripts/limpiar_datos_prueba.sql (RNF-01).
import { spawn } from 'node:child_process';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export type ResultadoProceso = { codigo: number | null; salidaError: string };

/** Rechaza si el proceso no arranca. */
export type Ejecutor = (
  comando: string,
  argumentos: string[],
  opciones: { cwd: string; entrada: string },
) => Promise<ResultadoProceso>;

export const ejecutorReal: Ejecutor = (comando, argumentos, { cwd, entrada }) =>
  new Promise((resolver, rechazar) => {
    const proceso = spawn(comando, argumentos, { cwd, stdio: ['pipe', 'ignore', 'pipe'] });
    let salidaError = '';
    proceso.stderr.setEncoding('utf8');
    proceso.stderr.on('data', (trozo: string) => {
      salidaError += trozo;
    });
    proceso.on('error', rechazar);
    proceso.on('close', (codigo) => resolver({ codigo, salidaError }));
    // Si el proceso termina sin leer la entrada (EPIPE), el motivo llega por su código y salida de error.
    proceso.stdin.on('error', () => {});
    proceso.stdin.end(entrada);
  });

// apps/web/pruebas-stack → raíz del repositorio, sin depender del directorio actual.
export const RAIZ_REPOSITORIO: string = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');

const citarParaShell = (valor: string) => `'${valor.replaceAll("'", "'\\''")}'`;

const errorDeLimpieza = (motivo: string) => new Error(`La limpieza de los datos de prueba falló: ${motivo}`);

export async function limpiarDatosPrueba(deps: {
  ejecutar: Ejecutor;
  entorno: Record<string, string | undefined>;
  avisar?: (mensaje: string) => void;
  patron?: string;
}): Promise<void> {
  const { ejecutar, entorno, avisar, patron } = deps;
  if (entorno.E2E_LIMPIEZA === 'no') {
    avisar?.('Limpieza de datos de prueba omitida (E2E_LIMPIEZA=no).');
    return;
  }

  const variablePatron = patron === undefined ? '' : ` -v patron=${citarParaShell(patron)}`;
  const orden = `psql -v ON_ERROR_STOP=1 -v accion=COMMIT${variablePatron} -U "$POSTGRES_USER" -d "$POSTGRES_DB"`;

  let resultado: ResultadoProceso;
  try {
    const entrada = await readFile(path.join(RAIZ_REPOSITORIO, 'scripts/limpiar_datos_prueba.sql'), 'utf8');
    resultado = await ejecutar('docker', ['compose', 'exec', '-T', 'db', 'sh', '-c', orden], {
      cwd: RAIZ_REPOSITORIO,
      entrada,
    });
  } catch (error) {
    throw errorDeLimpieza(error instanceof Error ? error.message : String(error));
  }

  if (resultado.codigo !== 0) {
    throw errorDeLimpieza(resultado.salidaError.trim() || `código de salida ${resultado.codigo}`);
  }
}
