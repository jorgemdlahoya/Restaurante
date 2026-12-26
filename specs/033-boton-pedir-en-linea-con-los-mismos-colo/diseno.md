---
feature: 033-boton-pedir-en-linea-con-los-mismos-colo
estado: borrador
---
# Diseño: Botón Pedir en línea con los mismos colores que el botón Acento de la vista previa de la paleta

## Enfoque elegido y alternativas descartadas

**Elegido — A. Ajustar el estilo `.pedir` de la tarjeta.** En `apps/web/src/publico/TarjetaSucursal.module.css` el
botón pasa a `color: var(--color-fondo)`, `font-weight: 700` y `border-radius: 0.5rem`, los mismos valores que `.acento`
de `apps/web/src/plataforma/VistaPreviaPaleta.module.css`. Conserva `background: var(--color-acento)`, el relleno, el
cursor y la atenuación del estado deshabilitado. Es el cambio mínimo, sólo de estilos, y respeta el Art. 15.

Descartadas:
- **B. Estilo compartido "botón de acento"** usado por la vista previa y por la tarjeta: acoplaría los módulos de
  plataforma y público por un solo botón.
- **C. Color del texto según el contraste** con el acento: no es lo pedido y la vista previa dejaría de coincidir.

## Arquitectura

Sólo frontend (`apps/web`). El tema de cada restaurante ya se aplica como variables CSS (`ProveedorTema`,
`aplicarPaleta`) en `DisenoRestaurante`, que envuelve el directorio público; la tarjeta las consume desde su módulo CSS.
No cambian componentes, rutas, API ni datos.

## Componentes

- **TarjetaSucursal.module.css (`.pedir`)**: fondo `var(--color-acento)`, texto `var(--color-fondo)`, peso 700, radio
  `0.5rem`; `.pedir:disabled` mantiene `opacity: 0.5` y `cursor: not-allowed`, por lo que el botón cerrado usa los
  mismos colores atenuados. Cubre: RF-01, RF-02
- **TarjetaSucursal.tsx**: sin cambios; sigue usando la clase `pedir` para el enlace (abierta) y el botón deshabilitado
  (cerrada), con el comportamiento de 008/RF-07. Cubre: RF-01, RF-02

## Datos

Ninguno. La paleta del restaurante ya llega en la identidad (`IdentidadDto.paleta`) y no cambia su formato.

## Manejo de errores

Sin casos nuevos. Si el restaurante no define acento o fondo, `resolverPaleta` usa la paleta por defecto, igual que hoy.

## Estrategia de pruebas

- **Playwright, suite simulada** (`apps/web/e2e/directorio.spec.ts`): con una identidad simulada cuya paleta tiene
  acento `#00B04F` y fondo `#FFFFFF`:
  - `033/RF-01: Pedir en línea de la sucursal abierta usa el acento de fondo y el color de fondo en el texto, en negrita`
    — `background-color` calculado `rgb(0, 176, 79)`, `color` `rgb(255, 255, 255)` y `font-weight` `700`.
  - `033/RF-02: Pedir en línea de la sucursal cerrada está deshabilitado con los mismos colores` — deshabilitado, mismos
    `background-color` y `color`.
- Vitest no comprueba estilos (jsdom no procesa los módulos CSS); `src/tema/sinColoresLiterales.test.ts` sigue vigilando
  RNF-01. Las pruebas existentes de 008/RF-07 vigilan RNF-02.
