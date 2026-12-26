---
feature: 034-limpieza-automatica-de-los-datos-que-cre
estado: borrador
---
# Diseño: Limpieza automática de los datos que crea la suite completa de Playwright

## Enfoque elegido y alternativas descartadas

**Elegido — A. Limpieza enganchada a la suite completa.** `playwright.stack.config.ts` declara un `globalSetup` y un
`globalTeardown` que ejecutan `scripts/limpiar_datos_prueba.sql` en modo borrado dentro del servicio `db` de
`docker compose`, desde la raíz del repositorio. Es la misma forma en que la suite ya corre en el servidor (con el
sistema levantado con `docker compose up`), reutiliza un script ya probado y no toca la API.

Descartadas:
- **B. Base de datos aparte para las pruebas:** la base real nunca se tocaría, pero obliga a levantar y mantener un
  segundo sistema en cada aceptación.
- **C. Ruta de la API "eliminar restaurante" usada por las pruebas:** introduce en producción un borrado físico de
  datos de negocio, contrario al Art. 13, y una capacidad peligrosa para un fin sólo de pruebas.

## Arquitectura

Sólo herramientas de prueba, en `apps/web/` y `scripts/`; la aplicación no cambia.

```
npx playwright test --config playwright.stack.config.ts      (cwd: apps/web, lo lanza /aceptar)
  ├─ globalSetup    → limpiarDatosPrueba()   (RF-02)
  ├─ pruebas de e2e-stack/
  └─ globalTeardown → limpiarDatosPrueba()   (RF-01; Playwright lo ejecuta aunque fallen pruebas)

limpiarDatosPrueba({ patron?, ejecutar, entorno })
  └─ ejecutar("docker", ["compose", "exec", "-T", "db", "sh", "-c",
              'psql -v ON_ERROR_STOP=1 -v accion=COMMIT [-v patron=…] -U "$POSTGRES_USER" -d "$POSTGRES_DB"'],
              { cwd: <raíz del repo>, stdin: scripts/limpiar_datos_prueba.sql })
```

La raíz del repositorio se obtiene de la ubicación del módulo (`apps/web/../..`), no del directorio actual, para que
funcione igual se lance desde `apps/web` o desde otro sitio.

## Componentes

- **`scripts/limpiar_datos_prueba.sql`** (ya existe): se amplía con un parámetro opcional `patron` (variable de psql,
  por defecto `e2e-%`). Selecciona `slug LIKE 'e2e-%' AND slug LIKE :'patron' AND slug <> 'rinconsitocdmx'`, de modo
  que un patrón más estrecho nunca sale del prefijo `e2e-`. Mantiene la transacción única y el orden de borrado.
  Cubre: RF-01, RF-02, RF-03
- **Módulo de limpieza (`limpiarDatosPrueba`)**, en TypeScript junto a la configuración de la suite completa:
  - recibe por inyección el ejecutor de procesos y el entorno (Art. 3), para poder probarlo sin Docker;
  - si `E2E_LIMPIEZA === 'no'`, no ejecuta nada y escribe el aviso «Limpieza de datos de prueba omitida
    (E2E_LIMPIEZA=no).»;
  - si no, ejecuta el comando de la sección Arquitectura con el script por la entrada estándar;
  - si el proceso no arranca o termina con código distinto de 0, lanza un error «La limpieza de los datos de prueba
    falló: <motivo>» con el error del proceso o su salida de error.
  Cubre: RF-01, RF-02, RF-04, RF-05
- **`globalSetup` / `globalTeardown` de la suite completa**: dos archivos que llaman a `limpiarDatosPrueba` con el
  ejecutor real (`child_process.spawn`) y `process.env`; registrados en `playwright.stack.config.ts`. Un error lanzado
  en ellos hace fallar la ejecución de Playwright. Cubre: RF-01, RF-02, RF-04, RF-05
- **Documentación**: `docs/ONBOARDING.md` (sección de la suite completa) explica que la suite limpia los restaurantes
  `e2e-` al empezar y al terminar, que necesita `docker compose` levantado desde la raíz del repositorio y la
  variable `E2E_LIMPIEZA=no`; también cómo correr el script a mano. Cubre: RF-05

## Datos

No cambia el esquema. Se borran filas de las tablas de un restaurante de prueba, en el orden que ya fija el script
(de las tablas hijas a `restaurantes`). La selección de restaurantes y de sucursales se hace una sola vez al principio
de la transacción.

## Manejo de errores

- `docker` no instalado, el servicio `db` no levantado o la raíz del repositorio sin `docker-compose.yml`: el proceso
  falla y la suite falla con el mensaje de RF-04 y la salida del comando.
- Error de SQL (p. ej. una tabla nueva con llave foránea a un restaurante de prueba que el script no borra):
  `ON_ERROR_STOP=1` aborta, la transacción se deshace y no se borra nada; la suite falla con RF-04. Una feature que
  añada una tabla de restaurante debe añadirla al script.
- `E2E_LIMPIEZA=no`: se omite con aviso y la suite sigue (RF-05).

## Estrategia de pruebas

- **Vitest** (módulo de limpieza, con un ejecutor simulado):
  - `034/RF-01: ejecuta el script de limpieza con accion=COMMIT en el servicio db` — comando, argumentos, directorio
    (raíz del repo) y que la entrada estándar es el contenido de `scripts/limpiar_datos_prueba.sql`.
  - `034/RF-03: un patrón más estrecho se pasa al script como variable patron`.
  - `034/RF-04: si el comando termina con error, falla con «La limpieza de los datos de prueba falló»` (código distinto
    de 0 y proceso que no arranca).
  - `034/RF-05: con E2E_LIMPIEZA=no no ejecuta nada y avisa`.
- **Playwright, suite completa** (`apps/web/e2e-stack/limpieza.spec.ts`, se ejecuta en la última `/aceptar`):
  - `034/RF-01: la limpieza borra un restaurante e2e- y sus datos` — da de alta `e2e-limp-<marca>` con una sucursal,
    llama a `limpiarDatosPrueba({ patron: 'e2e-limp-<marca>%' })` (sólo su propio restaurante, para no afectar a las
    pruebas que corren en paralelo) y comprueba que ya no aparece en la lista de restaurantes de la plataforma ni
    responde `/r/e2e-limp-<marca>`.
  - `034/RF-03: la limpieza no toca los restaurantes que no empiezan por e2e-` — el número y los slugs de los
    restaurantes de la plataforma sin prefijo `e2e-` son los mismos antes y después de la limpieza.
- RF-02 y RF-04 en el arranque y el cierre reales los cubren la configuración (`globalSetup`/`globalTeardown`
  registrados) y las pruebas Vitest del módulo; la propia aceptación ejecuta ambos.
- El script se verificó a mano contra los datos reales de la suite (29 restaurantes `e2e-`, dos restaurantes «reales»
  intactos fila por fila); la prueba de la suite completa lo vigila de aquí en adelante.
