---
feature: 032-menu-lateral-izquierdo-desplegable-para
estado: borrador
---
# Tareas: Menú lateral izquierdo desplegable para las opciones del portal del restaurante

> **Para quien ejecute:** `/implementar` decide el método. Los pasos usan casillas `- [ ]`.

**Objetivo:** que todas las pantallas con sesión del portal del restaurante tengan un botón de tres líneas que abre un
panel lateral izquierdo con las secciones del rol, y que Inicio deje de mostrar los botones de secciones.

**Arquitectura:** una lista única de secciones (`seccionesRestaurante.ts`) con funciones puras para las opciones
visibles por rol y la sección actual por ruta. Un componente `MenuLateral` (botón + `<dialog>` con `showModal()`) se
inserta en `EncabezadoMarca` a través de `MarcoRestaurante`, que ya usan las 16 pantallas con sesión. Sólo frontend.

**Stack:** React + TypeScript + Vite, React Router 8, TanStack Query, CSS Modules, Vitest + Testing Library (jsdom),
Playwright. Sin dependencias nuevas.

**Spec:** `specs/032-menu-lateral-izquierdo-desplegable-para/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Constitución: TDD (Art. 2); colores sólo con variables de tema, nunca literales (Art. 15.3, lo vigila
  `src/tema/sinColoresLiterales.test.ts`); onboarding, glosario y mapa de arquitectura alineados con el código en la
  misma tarea (Art. 5.3–5.4). No se toca el backend ni `RutaProtegida`.
- Nombres de pruebas: `it("032/RF-NN: …")` en Vitest y `test("032/RF-NN: …")` en Playwright.
- Textos exactos: botón «Abrir menú» (nombre accesible), botón «Cerrar menú» (nombre accesible, muestra «×»), diálogo
  `aria-label="Menú"`, navegación `aria-label="Secciones"`, opción «Inicio», texto de Inicio «Abre el menú para ver las
  secciones.».
- Orden de secciones: Sucursales, Menú, Modificadores, Agotados, Cocina, Caja, Impresoras, Usuarios (siempre después
  de «Inicio» y una línea divisoria).
- Rutas (relativas a `/r/<slug>/`): Inicio `inicio`; Sucursales `sucursales`; Menú `menu/categorias`; Modificadores
  `menu/modificadores`; Agotados `disponibilidad`; Cocina `tablero/cocina`; Caja `tablero/caja`; Impresoras
  `impresoras`; Usuarios `usuarios`.
- Roles por sección: Sucursales, Menú, Modificadores → `administrador_general`; Agotados → los cuatro roles; Cocina →
  `ROLES_COCINA`; Caja → `ROLES_CAJA`; Impresoras → `ROLES_IMPRESORAS`; Usuarios → `administrador_general` y
  `administrador_sucursal`.
- Sección actual por ruta: la tabla de RF-04 de `requerimiento.md`; `elegir-sucursal` y cualquier otra ruta → ninguna.
- Panel: `min(20rem, 85vw)` de ancho, alto completo, `overflow-y: auto`; áreas de toque ≥ 44 × 44 px; sin animación con
  `prefers-reduced-motion: reduce`.
- Comandos: `cd apps/web && npx vitest run`, `npx playwright test`; la suite completa
  (`npx playwright test --config playwright.stack.config.ts`) corre en la última `/aceptar`.

## Enfoque de revisión

Casos que el spec implica sin nombrarlos; cada uno tiene su prueba en la tarea indicada:

1. Una ruta con el slug en otra capitalización o con barra final (`/r/La-Esquina/usuarios/`) sigue marcando la sección
   correcta (T-01).
2. Una ruta que empieza igual que otra sección pero no es suya (`menu/modificadores` no debe marcar Menú por empezar
   con `menu/`) (T-01).
3. Al navegar con «Atrás» del navegador mientras el panel está abierto, el panel no queda abierto sobre la nueva
   pantalla (T-02).
4. Abrir y cerrar el panel varias veces seguidas no deja el fondo bloqueado ni el foco perdido (T-02).
5. Con las pruebas que ocultan una opción a un rol, comprobar con el panel **abierto**: con el panel cerrado los
   enlaces no se ven para ningún rol y la prueba pasaría sin probar nada (T-03).

---

### T-01 [RF-02, RF-03, RF-04]: Secciones del portal por rol y por ruta

**Archivos:**
- Crear: `apps/web/src/restaurante/seccionesRestaurante.ts`
- Test: `apps/web/src/restaurante/seccionesRestaurante.test.ts`

**Interfaces:**
- Consume: `ROLES_COCINA` (`tablero/TableroCocinaPagina.tsx`), `ROLES_CAJA` (`tablero/TableroCajaPagina.tsx`),
  `ROLES_IMPRESORAS` (`impresoras/ImpresorasPagina.tsx`), `type Rol` (`api/auth`).
- Produce:
  - `type SeccionRestaurante = { nombre: string; ruta: string }` (`ruta` relativa al slug, sin barra inicial);
  - `SECCION_INICIO: SeccionRestaurante` = `{ nombre: 'Inicio', ruta: 'inicio' }`;
  - `seccionesVisibles(rol: Rol): SeccionRestaurante[]`: las secciones del rol, en el orden global, sin Inicio;
  - `seccionActual(rutaRelativa: string): string | null`: nombre de la sección (incluido `'Inicio'`) o `null`;
    `rutaRelativa` es la ruta tras `/r/<slug>/`, con o sin barra final.
  - `rutaRelativa(pathname: string): string`: quita `/r/<slug>/` y la barra final del `pathname`.

- [ ] **Paso 1: tests rojos**:
  - `032/RF-03: administrador_general ve las 8 secciones en orden`: `seccionesVisibles('administrador_general')`
    nombres = `['Sucursales','Menú','Modificadores','Agotados','Cocina','Caja','Impresoras','Usuarios']`.
  - `032/RF-03: administrador_sucursal ve Agotados, Cocina, Caja, Impresoras y Usuarios`.
  - `032/RF-03: cajero ve Agotados y Caja` y `032/RF-03: cocinero ve Agotados y Cocina`.
  - `032/RF-02: cada sección apunta a su ruta` (las nueve rutas de las restricciones globales, Inicio incluido).
  - `032/RF-04: seccionActual marca la sección de cada ruta` con `it.each` sobre: `inicio`→Inicio; `sucursales`,
    `sucursales/centro`→Sucursales; `menu/categorias`, `menu/categorias/abc/platillos`, `menu/platillos/abc/variantes`,
    `menu/platillos/abc/modificadores`→Menú; `menu/modificadores`, `menu/modificadores/abc/opciones`→Modificadores;
    `disponibilidad`→Agotados; `tablero/cocina`→Cocina; `tablero/caja`→Caja; `impresoras`→Impresoras;
    `usuarios`→Usuarios.
  - `032/RF-04: elegir-sucursal y rutas desconocidas no marcan ninguna` (`elegir-sucursal`, `login`, `xyz` → `null`).
  - `032/RF-04: rutaRelativa quita el slug sin importar mayúsculas y la barra final` (`/r/La-Esquina/usuarios/` →
    `usuarios`) (Enfoque de revisión 1 y 2).
- [ ] **Paso 2:** `cd apps/web && npx vitest run src/restaurante/seccionesRestaurante.test.ts` → FAIL (módulo no
  existe).
- [ ] **Paso 3: implementar** una lista ordenada de entradas `{ nombre, ruta, roles, patrones: RegExp[] }` con patrones
  anclados (`^menu/platillos/[^/]+/(variantes|modificadores)$`, etc.) para que `menu/modificadores` no coincida con
  Menú.
- [ ] **Paso 4:** el mismo comando → PASS; `npx vitest run` completo → PASS.
- [ ] **Paso 5:** commit `feat(032): secciones del portal por rol y por ruta`.

### T-02 [RF-01, RF-02, RF-04, RF-05, RF-06, RF-07]: Componente MenuLateral

**Archivos:**
- Crear: `apps/web/src/restaurante/MenuLateral.tsx`, `apps/web/src/restaurante/MenuLateral.module.css`
- Modificar: `apps/web/src/pruebas/setup.ts` (jsdom 31 no implementa `HTMLDialogElement.showModal` ni `close`:
  simularlos poniendo y quitando el atributo `open` y disparando `close`, sólo si no existen)
- Test: `apps/web/src/restaurante/MenuLateral.test.tsx`

**Interfaces:**
- Consume: `seccionesVisibles`, `seccionActual`, `rutaRelativa`, `SECCION_INICIO` (T-01).
- Produce: `MenuLateral({ slug, nombreRestaurante, rol }: { slug: string; nombreRestaurante: string; rol: Rol })`.
  Botón `type="button"` con `aria-label="Abrir menú"`, `aria-haspopup="dialog"`, `aria-expanded`; `<dialog
  aria-label="Menú">` con el nombre del restaurante, botón `aria-label="Cerrar menú"` (texto «×»), `<nav
  aria-label="Secciones">` con `<Link>` a `/r/<slug>/<ruta>` para Inicio, un `<hr>` y las secciones visibles; la actual
  con `aria-current="page"`.

- [ ] **Paso 1: tests rojos** (montar en `createMemoryRouter` con rutas `/r/:slug/*`):
  - `032/RF-01: muestra el botón «Abrir menú» con el panel cerrado` (`aria-expanded="false"`, diálogo sin `open`).
  - `032/RF-02: al pulsar «Abrir menú» muestra el nombre del restaurante, Inicio y las secciones del rol`
    (cajero: enlaces Inicio, Agotados y Caja, en ese orden, y ningún otro).
  - `032/RF-04: la sección de la ruta actual lleva aria-current="page"` (en `/r/la-esquina/menu/platillos/p1/variantes`
    el enlace «Menú» lo lleva y «Inicio» no).
  - `032/RF-05: elegir una opción navega a su ruta y cierra el panel`.
  - `032/RF-06: «Cerrar menú», Esc y el clic en el fondo cierran sin navegar y devuelven el foco a «Abrir menú»`
    (`it.each` de las tres formas; el clic en el fondo es un clic cuyo `target` es el propio `<dialog>`).
  - `032/RF-07: al abrir, el foco está en «Cerrar menú»`.
  - `032/RF-05: al cambiar de ruta con el panel abierto (Atrás), el panel queda cerrado` (Enfoque de revisión 3).
  - `032/RF-06: abrir y cerrar tres veces deja el foco en «Abrir menú» y el diálogo cerrado` (Enfoque de revisión 4).
- [ ] **Paso 2:** `cd apps/web && npx vitest run src/restaurante/MenuLateral.test.tsx` → FAIL.
- [ ] **Paso 3: implementar**: `useRef` al diálogo y al botón; abrir con `showModal()` y foco en «Cerrar menú»;
  cerrar con `close()` en ×, en el evento `cancel` (Esc, con `preventDefault` y cierre propio), en `onClick` del
  diálogo cuando `event.target === dialog` y al elegir un enlace; en el evento `close` devolver el foco al botón y
  poner `aria-expanded="false"`; un `useEffect` sobre `location.pathname` cierra el panel. Icono SVG de tres líneas con
  `stroke="currentColor"` y `aria-hidden="true"`. CSS: panel a la izquierda, `::backdrop` oscurecido, animación de
  entrada desactivada en `prefers-reduced-motion: reduce`, colores sólo con `var(--color-…)`, objetivos ≥ 44 px.
- [ ] **Paso 4:** el mismo comando → PASS; `npx vitest run` completo → PASS (incluye `sinColoresLiterales`).
- [ ] **Paso 5:** commit `feat(032): componente MenuLateral`.

### T-03 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-06, RF-08]: Menú en el portal e Inicio sin botones
UI: sí

**Archivos:**
- Modificar: `apps/web/src/restaurante/EncabezadoMarca.tsx` (prop opcional `menu?: ReactNode`, antes del logo dentro
  de `.marca`), `apps/web/src/restaurante/MarcoRestaurante.tsx` (con sesión pasa `<MenuLateral slug nombreRestaurante
  rol>`), `apps/web/src/restaurante/InicioRestaurante.tsx` y `InicioRestaurante.module.css` (quitar el `<nav>` de
  botones y los estilos `.secciones`/`.enlace`; añadir el texto «Abre el menú para ver las secciones.»)
- Test Vitest: `apps/web/src/restaurante/InicioRestaurante.test.tsx` (adaptar las pruebas de 021/RF-09 para que abran
  el menú), nuevo `apps/web/src/restaurante/MarcoRestaurante.test.tsx`
- Playwright: crear `apps/web/e2e/menuLateral.spec.ts` y `apps/web/e2e/navegacion.ts` con
  `abrirSeccion(page: Page, nombre: string): Promise<void>` (pulsa «Abrir menú» y el enlace `nombre` dentro del diálogo
  «Menú»); modificar las pruebas de `e2e/` que navegaban con los botones de Inicio: `sucursales`, `impresoras`,
  `usuarios`, `tableroCocina`, `tableroCaja`, `disponibilidad`, `sesionTerminada`, `categorias` y `modificadores`
  (`.spec.ts`). Las que comprueban que un rol **no** ve una opción abren antes el menú (Enfoque de revisión 5).
- Docs: `docs/ONBOARDING.md` (líneas que dicen «enlaces `Cocina` y `Caja` en el inicio» y «enlace `Impresoras` en el
  inicio» → «en el menú lateral»), `docs/context/architecture-map.md` (las menciones de «`InicioRestaurante` enlaza…»
  pasan a `MenuLateral`/`seccionesRestaurante`, y una línea nueva bajo la sección de la feature 032),
  `docs/context/glossary.md` (término «Menú lateral»).

**Interfaces:**
- Consume: `MenuLateral` (T-02), `seccionesVisibles` (T-01).
- Produce: `EncabezadoMarca` con `menu?: ReactNode`; `abrirSeccion` en `e2e/navegacion.ts` (lo copia T-04 para
  `e2e-stack/`).

- [ ] **Paso 1: tests rojos Vitest**:
  - `032/RF-01: con sesión, MarcoRestaurante muestra «Abrir menú» antes del logo` (el botón precede al `img` del logo
    en el orden del documento).
  - `032/RF-01: EncabezadoMarca sin la prop menu no muestra el botón`.
  - `032/RF-08: Inicio muestra el título, «Abre el menú para ver las secciones.» y ningún enlace de sección fuera del
    menú` (con el panel cerrado no hay enlaces visibles de Sucursales…Usuarios).
  - `032/RF-08: Inicio sigue mostrando el aviso de sin sucursales cuando mi-sesion no trae sucursales`.
  - Adaptar `021/RF-09: … ve el enlace "Impresoras"` y `… no ve el enlace "Impresoras"` para que pulsen «Abrir menú»
    antes de buscar el enlace.
- [ ] **Paso 2: tests rojos Playwright** en `e2e/menuLateral.spec.ts`:
  - `032/RF-02: el administrador general abre el menú desde Inicio y va a Sucursales`.
  - `032/RF-04: en Sucursales, el menú marca Sucursales como actual`.
  - `032/RF-05: desde Sucursales pasa a Usuarios sin volver a Inicio`.
  - `032/RF-03: un cajero sólo ve Inicio, Agotados y Caja en el menú`.
  - `032/RF-06: Esc y el clic fuera cierran el menú sin cambiar de pantalla`.
  - `032/RF-01: a 320 px de ancho el panel cabe sin desplazamiento horizontal` (RNF-01: `scrollWidth` del documento ≤
    `clientWidth` con el panel abierto).
  - Pasar a `abrirSeccion` las pruebas existentes de `e2e/` listadas arriba.

  Comprobar que fallan (`cd apps/web && npx playwright test`) y hacer commit de las pruebas solas.
- [ ] **Paso 3: implementar** (fase verde con Ralph Loop, según `/implementar`): la prop `menu` en `EncabezadoMarca`,
  el `MenuLateral` en `MarcoRestaurante` con `identidad.slug`, `identidad.nombre` y `sesion.rol`, e Inicio sin botones;
  actualizar ONBOARDING, mapa de arquitectura y glosario.
- [ ] **Paso 4:** `cd apps/web && npx vitest run && npx playwright test` → PASS.
- [ ] **Paso 5:** commit `feat(032): menú lateral en el portal del restaurante`.

### T-04 [RF-02, RF-05]: Navegación de la suite completa con el menú lateral

**Archivos:**
- Crear: `apps/web/e2e-stack/navegacion.ts` (mismo `abrirSeccion` que `e2e/navegacion.ts`)
- Modificar: las pruebas de `apps/web/e2e-stack/` que navegaban con los botones de Inicio: `arranquePedido.ts`,
  `whatsappOpciones`, `sucursales`, `menuPublico`, `platillos`, `directorio`, `usuarios`, `opciones`, `eleccion`,
  `disponibilidad`, `variantes`, `registroPedido`, `categorias` y `modificadores` (`.spec.ts`).

**Interfaces:**
- Consume: `abrirSeccion` (T-03), la interfaz del menú de T-03.

- [ ] **Paso 1:** sustituir cada `page.getByRole('link', { name: '<Sección>' })…click()` que parte de Inicio por
  `abrirSeccion(page, '<Sección>')`; las comprobaciones de que un rol no ve una opción, con el panel abierto. No se
  cambia ninguna otra aserción.
- [ ] **Paso 2: verificar** que no queda ningún clic a botones de Inicio:
  `cd apps/web && grep -rnE "getByRole\('link', \{ name: '(Sucursales|Menú|Modificadores|Agotados|Cocina|Caja|Impresoras|Usuarios)'" e2e-stack`
  → sólo coincidencias dentro de `abrirSeccion` o de pantallas que no son Inicio (revisarlas una por una);
  `npx tsc --noEmit -p .` → sin errores; `npx playwright test --config playwright.stack.config.ts --list` → lista las
  pruebas sin errores de carga.
- [ ] **Paso 3:** si hay Docker disponible, levantar el sistema (`docker compose up -d --build` con un `.env` de
  prueba) y ejecutar `npx playwright test --config playwright.stack.config.ts` → PASS; si no, queda para la última
  `/aceptar`, que la ejecuta en el servidor.
- [ ] **Paso 4:** commit `test(032): la suite completa navega con el menú lateral`.
