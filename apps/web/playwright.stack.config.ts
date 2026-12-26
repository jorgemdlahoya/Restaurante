import { defineConfig } from '@playwright/test';

// Suite completa contra el sistema levantado con `docker compose up` (sin webServer).
// La interfaz se sirve en E2E_BASE_URL (por defecto http://localhost:8080, servicio `web`).
// salud.spec.ts usa su propia E2E_API_URL (por defecto http://localhost:5000).
export default defineConfig({
  testDir: 'e2e-stack',
  // 034: borra los restaurantes `e2e-` al empezar y al terminar (E2E_LIMPIEZA=no lo omite).
  globalSetup: './pruebas-stack/prepararSuite.ts',
  globalTeardown: './pruebas-stack/cerrarSuite.ts',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:8080',
  },
});
