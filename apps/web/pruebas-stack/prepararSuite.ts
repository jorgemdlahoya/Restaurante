// 034/RF-02: globalSetup de la suite completa; borra los restos `e2e-` antes de la primera prueba.
// Si la limpieza falla, el error se propaga y Playwright hace fallar la ejecución (RF-04).
import { ejecutorReal, limpiarDatosPrueba } from './limpiezaDatosPrueba';

export default async function prepararSuite(): Promise<void> {
  await limpiarDatosPrueba({ ejecutar: ejecutorReal, entorno: process.env, avisar: console.warn });
}
