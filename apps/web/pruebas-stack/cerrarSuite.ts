// 034/RF-01: globalTeardown de la suite completa; borra los restaurantes `e2e-` que dejaron las pruebas.
// Si la limpieza falla, el error se propaga y Playwright hace fallar la ejecución (RF-04).
import { ejecutorReal, limpiarDatosPrueba } from './limpiezaDatosPrueba';

export default async function cerrarSuite(): Promise<void> {
  await limpiarDatosPrueba({ ejecutar: ejecutorReal, entorno: process.env, avisar: console.warn });
}
