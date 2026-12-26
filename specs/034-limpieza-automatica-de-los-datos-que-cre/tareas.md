---
feature: 034-limpieza-automatica-de-los-datos-que-cre
estado: borrador
---
# Tareas: Limpieza automática de los datos que crea la suite completa de Playwright

> **Para quien ejecute:** `/implementar` decide el método. Los pasos usan casillas `- [ ]`.

**Objetivo:** que la suite completa de Playwright borre, al empezar y al terminar, los restaurantes `e2e-` que crea,
sin tocar nunca los demás.

**Arquitectura:** un módulo TypeScript `limpiarDatosPrueba` (ejecutor de procesos y entorno inyectados) lanza
`scripts/limpiar_datos_prueba.sql` con `accion=COMMIT` dentro del servicio `db` de `docker compose`;
`playwright.stack.config.ts` lo llama desde `globalSetup` y `globalTeardown`. La aplicación no cambia.

**Stack:** TypeScript (Node), Vitest (entorno `node`), Playwright (suite completa), PostgreSQL 16 (`psql`).

**Spec:** `specs/034-limpieza-automatica-de-los-datos-que-cre/requerimiento.md` y `diseno.md`.

## Restricciones globales

- `scripts/limpiar_datos_prueba.sql` es la única definición de qué se borra (RNF-01); una sola transacción (RNF-02).
- Nunca se borra un restaurante cuyo slug no empiece por `e2e-`, ni `rinconsitocdmx`, ni el administrador de plataforma (RF-03).
- Mensaje de error exacto: `La limpieza de los datos de prueba falló: <motivo>` (RF-04).
- Aviso exacto: `Limpieza de datos de prueba omitida (E2E_LIMPIEZA=no).` (RF-05).
- Sin secretos en el repositorio: las credenciales salen de `$POSTGRES_USER`/`$POSTGRES_DB` dentro del contenedor `db` (Art. 1).
- Dependencias inyectadas (Art. 3): el módulo no llama a `spawn` ni lee `process.env` directamente.
- Nombres de pruebas: `034/RF-NN: …`. No se tocan la API, la interfaz ni el esquema (RNF-04).
- Comandos: `cd apps/web && npx vitest run pruebas-stack`, `npx tsc --noEmit`.

## Enfoque de revisión

1. Un `patron` que no empiece por `e2e-` (p. ej. `%`) no debe ampliar la selección: el script exige además
   `slug LIKE 'e2e-%'` (T-01, prueba Vitest de RF-03 y prueba de la suite completa en T-03).
2. Un `patron` con comillas no debe romper el SQL: se pasa como variable de psql y se usa con `:'patron'` (T-01).
3. El proceso que no arranca (`docker` ausente, evento `error`) debe fallar igual que un código de salida ≠ 0 (T-01).
4. La raíz del repositorio se calcula desde la ubicación del módulo, no desde `process.cwd()` (T-01).
5. `globalTeardown` corre aunque fallen pruebas; un error en él hace fallar la ejecución (T-02, comportamiento de Playwright).

---

### T-01 [RF-01, RF-03, RF-04, RF-05]: Módulo limpiarDatosPrueba y patrón en el script

**Archivos:**
- Crear: `apps/web/pruebas-stack/limpiezaDatosPrueba.ts`
- Crear: `apps/web/pruebas-stack/limpiezaDatosPrueba.test.ts` (primera línea `// @vitest-environment node`)
- Modificar: `scripts/limpiar_datos_prueba.sql` (variable `patron`)
- Modificar: `apps/web/tsconfig.json` (añadir `"pruebas-stack"` a `include`)

**Interfaces:**
- Produce:
  ```ts
  export type ResultadoProceso = { codigo: number | null; salidaError: string };
  export type Ejecutor = (
    comando: string, argumentos: string[], opciones: { cwd: string; entrada: string },
  ) => Promise<ResultadoProceso>;  // rechaza si el proceso no arranca
  export const ejecutorReal: Ejecutor;  // child_process.spawn, escribe `entrada` por stdin
  export const RAIZ_REPOSITORIO: string; // path.resolve(<dir del módulo>, '../..')
  export async function limpiarDatosPrueba(deps: {
    ejecutar: Ejecutor; entorno: Record<string, string | undefined>;
    avisar?: (mensaje: string) => void; patron?: string;
  }): Promise<void>;
  ```

- [ ] **Paso 1: tests rojos** en `limpiezaDatosPrueba.test.ts`, con un `Ejecutor` simulado (`vi.fn`):
  - `034/RF-01: ejecuta el script de limpieza con accion=COMMIT en el servicio db` — se llama una vez con
    `'docker'`, argumentos `['compose', 'exec', '-T', 'db', 'sh', '-c', <cmd>]` donde `<cmd>` contiene
    `psql -v ON_ERROR_STOP=1 -v accion=COMMIT` y `-U "$POSTGRES_USER" -d "$POSTGRES_DB"`; `cwd` es `RAIZ_REPOSITORIO`
    (que contiene `docker-compose.yml`) y `entrada` es el contenido de `scripts/limpiar_datos_prueba.sql`.
  - `034/RF-03: un patrón más estrecho se pasa al script como variable patron` — con `patron: "e2e-limp-1%"`, `<cmd>`
    contiene `-v patron=` con el valor entre comillas simples de shell; sin `patron`, no aparece `-v patron`.
  - `034/RF-03: el script sólo selecciona slugs e2e- aunque el patrón sea más amplio` — el texto del script contiene
    `slug LIKE 'e2e-%' AND slug LIKE :'patron'` y `slug <> 'rinconsitocdmx'`.
  - `034/RF-04: si el comando termina con error, falla con «La limpieza de los datos de prueba falló»` — con
    `{ codigo: 3, salidaError: 'ERROR: x' }` rechaza con un error cuyo mensaje empieza por
    `La limpieza de los datos de prueba falló:` y contiene `ERROR: x`.
  - `034/RF-04: si el proceso no arranca, falla con el mismo mensaje` — el ejecutor rechaza con `spawn docker ENOENT`.
  - `034/RF-05: con E2E_LIMPIEZA=no no ejecuta nada y avisa` — `ejecutar` no se llama y `avisar` recibe
    `Limpieza de datos de prueba omitida (E2E_LIMPIEZA=no).`.

  Ejecutar `cd apps/web && npx vitest run pruebas-stack` → FAIL (módulo inexistente).
- [ ] **Paso 2: implementar** el módulo. El valor de `patron` se cita para `sh` (comillas simples, escapando `'`).
  En el script: `\if :{?patron} \else \set patron 'e2e-%' \endif` y la selección
  `WHERE slug LIKE 'e2e-%' AND slug LIKE :'patron' AND slug <> 'rinconsitocdmx'`; el comentario de cabecera documenta
  `-v patron=…`.
- [ ] **Paso 3:** `cd apps/web && npx vitest run pruebas-stack && npx tsc --noEmit` → PASS.
- [ ] **Paso 4:** commit `feat(034): módulo de limpieza de datos de prueba`.

### T-02 [RF-01, RF-02, RF-04, RF-05]: Limpieza al empezar y al terminar la suite completa

**Archivos:**
- Crear: `apps/web/pruebas-stack/prepararSuite.ts` y `apps/web/pruebas-stack/cerrarSuite.ts` (cada uno
  `export default async function` que llama a `limpiarDatosPrueba({ ejecutar: ejecutorReal, entorno: process.env, avisar: console.warn })`)
- Crear: `apps/web/pruebas-stack/suite.test.ts` (`// @vitest-environment node`)
- Modificar: `apps/web/playwright.stack.config.ts` (`globalSetup: './pruebas-stack/prepararSuite.ts'`,
  `globalTeardown: './pruebas-stack/cerrarSuite.ts'`)
- Modificar: `docs/ONBOARDING.md` (sección de la suite completa)

**Interfaces:**
- Consume: `limpiarDatosPrueba`, `ejecutorReal` (T-01).

- [ ] **Paso 1: tests rojos** en `suite.test.ts`, con `vi.mock('./limpiezaDatosPrueba', …)` para espiar
  `limpiarDatosPrueba` sin ejecutar Docker:
  - `034/RF-02: la suite completa limpia antes de la primera prueba` — `playwright.stack.config.ts` declara
    `globalSetup` que resuelve a `pruebas-stack/prepararSuite.ts`, y su export por defecto llama una vez a
    `limpiarDatosPrueba` con `ejecutar: ejecutorReal` y `entorno: process.env`.
  - `034/RF-01: la suite completa limpia al terminar` — lo mismo con `globalTeardown` y `cerrarSuite.ts`.
  - `034/RF-04: un fallo de la limpieza hace fallar el arranque y el cierre de la suite` — si `limpiarDatosPrueba`
    rechaza, el export por defecto de ambos archivos rechaza con el mismo error.

  Ejecutar `cd apps/web && npx vitest run pruebas-stack` → FAIL.
- [ ] **Paso 2: implementar** los dos archivos y registrar ambos en la configuración.
- [ ] **Paso 3: documentar** en `docs/ONBOARDING.md`: la suite completa borra los restaurantes `e2e-` al empezar y
  al terminar con `scripts/limpiar_datos_prueba.sql`; necesita `docker compose` levantado desde la raíz del
  repositorio; `E2E_LIMPIEZA=no` la omite (RF-05); un fallo de la limpieza hace fallar la suite; cómo correr el script
  a mano (vista previa y `-v accion=COMMIT`); toda tabla nueva con datos de restaurante debe añadirse al script.
- [ ] **Paso 4:** `cd apps/web && npx vitest run && npx tsc --noEmit` → PASS.
- [ ] **Paso 5:** commit `feat(034): la suite completa limpia los datos de prueba al empezar y al terminar`.

### T-03 [RF-01, RF-03]: Prueba de la limpieza contra el sistema real

**Archivos:**
- Crear: `apps/web/e2e-stack/limpieza.spec.ts`

**Interfaces:**
- Consume: `limpiarDatosPrueba`, `ejecutorReal` (T-01); `crearRestauranteConSucursalAbierta(page, prefijo)` de
  `e2e-stack/arranquePedido.ts` (devuelve `{ slug, … }`, slug `<prefijo>-<marca>`); `POST /api/plataforma/auth/login`
  (`{ token }`) y `GET /api/plataforma/restaurantes` (`Restaurante[]` con `slug`) con `ADMIN_USERNAME`/`ADMIN_PASSWORD`;
  `GET /api/r/{slug}/identidad` (200 si existe, 404 si no).

- [ ] **Paso 1: escribir** las pruebas (sólo corren en la última `/aceptar`, contra el sistema levantado):
  - `034/RF-01: la limpieza borra un restaurante e2e- y sus datos` — crea `e2e-limp-<marca>` con su sucursal; con
    `limpiarDatosPrueba({ patron: `${slug}%`, ejecutar: ejecutorReal, entorno: process.env })` (sólo su restaurante,
    para no afectar a las pruebas en paralelo) el slug ya no aparece en `GET /api/plataforma/restaurantes` y
    `GET /api/r/<slug>/identidad` responde 404.
  - `034/RF-03: la limpieza no toca los restaurantes que no empiezan por e2e-` — la lista ordenada de slugs sin prefijo
    `e2e-` de `GET /api/plataforma/restaurantes` es igual antes y después de la limpieza de la prueba anterior
    (mismo test o `test.describe.serial`).
- [ ] **Paso 2:** `cd apps/web && npx tsc --noEmit && npx playwright test --config playwright.stack.config.ts --list`
  → compila y lista `034/RF-01` y `034/RF-03`. La ejecución real ocurre en `/aceptar HU-01` en el servidor.
- [ ] **Paso 3:** commit `test(034): prueba de la limpieza en la suite completa`.
