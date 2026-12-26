---
feature: 033-boton-pedir-en-linea-con-los-mismos-colo
estado: borrador
---
# Tareas: Botón Pedir en línea con los mismos colores que el botón Acento de la vista previa de la paleta

> **Para quien ejecute:** `/implementar` decide el método. Los pasos usan casillas `- [ ]`.

**Objetivo:** que el botón "Pedir en línea" del directorio público se vea como el botón "Acento" de la vista previa de
la paleta: fondo de acento, texto del color de fondo, negrita.

**Arquitectura:** sólo estilos. Se ajusta la clase `.pedir` de `TarjetaSucursal.module.css` a los valores de `.acento`
de `VistaPreviaPaleta.module.css`; el componente, las rutas y la API no cambian.

**Stack:** React + TypeScript + Vite, CSS Modules, Playwright (suite simulada).

**Spec:** `specs/033-boton-pedir-en-linea-con-los-mismos-colo/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Colores sólo con variables de tema (`var(--color-acento)`, `var(--color-fondo)`), nunca literales en CSS (Art. 15.3;
  lo vigila `src/tema/sinColoresLiterales.test.ts`).
- No cambia el comportamiento de 008/RF-07: destino del enlace, botón deshabilitado en la sucursal cerrada y su texto.
- Nombres de pruebas: `test('033/RF-NN: …')`.
- Comandos: `cd apps/web && npx playwright test e2e/directorio.spec.ts`, `npx vitest run`, `npx playwright test`.

## Enfoque de revisión

1. El botón deshabilitado se atenúa con `opacity`, que no cambia `color` ni `background-color` calculados: la prueba de
   RF-02 compara esos dos valores y comprueba además que el botón sigue deshabilitado (T-01).
2. La paleta de la prueba debe usar colores distintos de la paleta por defecto, para que la prueba falle si el estilo
   tomara el color por defecto o el color oscuro (T-01).

---

### T-01 [RF-01, RF-02]: Pedir en línea con los colores de acento de la vista previa
UI: sí

**Archivos:**
- Modificar: `apps/web/src/publico/TarjetaSucursal.module.css` (`.pedir`)
- Playwright: modificar `apps/web/e2e/directorio.spec.ts`

**Interfaces:**
- Consume: `simularIdentidad`, `simularDirectorio`, `sucursalDirectorio` (ya existen en `e2e/`).
- Produce: nada nuevo.

- [ ] **Paso 1: tests rojos Playwright** en `e2e/directorio.spec.ts`, con una identidad
  `{ nombre: 'La Esquina', slug: 'la-esquina', paleta: { acento: '#00B04F', fondo: '#FFFFFF', oscuro: '#111111' }, logoUrl: null }`
  y las sucursales `CENTRO` (abierta) y `NORTE` (cerrada):
  - `033/RF-01: Pedir en línea de la sucursal abierta usa el acento de fondo y el color de fondo en el texto, en negrita`:
    en el enlace de Centro, `toHaveCSS('background-color', 'rgb(0, 176, 79)')`,
    `toHaveCSS('color', 'rgb(255, 255, 255)')` y `toHaveCSS('font-weight', '700')`.
  - `033/RF-02: Pedir en línea de la sucursal cerrada está deshabilitado con los mismos colores`: el botón de Norte
    `toBeDisabled()`, `toHaveCSS('background-color', 'rgb(0, 176, 79)')` y `toHaveCSS('color', 'rgb(255, 255, 255)')`.

  Comprobar que fallan (`cd apps/web && npx playwright test e2e/directorio.spec.ts`: hoy el texto sale
  `rgb(17, 17, 17)` y el peso `600`) y hacer commit de las pruebas solas.
- [ ] **Paso 2: implementar** (fase verde con Ralph Loop, según `/implementar`): en `.pedir`,
  `color: var(--color-fondo)`, `font-weight: 700` y `border-radius: 0.5rem`; el resto (`background`, relleno, cursor y
  `.pedir:disabled`) no cambia.
- [ ] **Paso 3:** `cd apps/web && npx vitest run && npx playwright test` → PASS (incluye `sinColoresLiterales` y
  008/RF-07).
- [ ] **Paso 4:** commit `feat(033): Pedir en línea con los colores de acento de la vista previa`.
