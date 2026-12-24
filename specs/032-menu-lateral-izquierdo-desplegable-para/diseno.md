---
feature: 032-menu-lateral-izquierdo-desplegable-para
estado: borrador
---
# Diseño: Menú lateral izquierdo desplegable para las opciones del portal del restaurante

## Enfoque elegido y alternativas descartadas

**Enfoque A (elegido): panel propio sobre el elemento `<dialog>` del navegador.** El botón de tres líneas abre un
`<dialog>` con `showModal()`, colocado a la izquierda y a toda la altura. El navegador ya resuelve el fondo
(`::backdrop`), la tecla Esc, que el resto de la pantalla no reciba foco ni clics y el orden de las capas. No agrega
dependencias.

Descartados:

- **B. Librería de menús o cajones.** Trae animaciones y accesibilidad listas, pero suma una dependencia para un solo
  panel, y el `<dialog>` del navegador ya cubre lo necesario.
- **C. Barra lateral fija en computadora y desplegable en celular.** Ahorra un clic en pantallas grandes, pero resta
  ancho a los tableros de Cocina y Caja y no es el estilo de GitHub que pidió el usuario.

## Arquitectura

Todo el cambio está en `apps/web/src/restaurante/`. Las 16 pantallas con sesión del restaurante ya usan
`MarcoRestaurante`, que dibuja `EncabezadoMarca`; el menú entra ahí una sola vez y ninguna pantalla necesita
cambios.

```
MarcoRestaurante (sesión, identidad, ruta actual)
 └─ EncabezadoMarca
     ├─ MenuLateral  ← botón «Abrir menú» + <dialog> con las opciones
     ├─ logo y nombre
     └─ selector de sucursal · saludo · Cerrar sesión   (sin cambios)
```

`MenuLateral` recibe el slug, el nombre del restaurante y el rol. Toma la ruta actual con `useLocation` y calcula las
opciones visibles y la actual con funciones puras de `seccionesRestaurante.ts`.

## Componentes

- **`seccionesRestaurante.ts`** (nuevo). Lista única y ordenada de secciones; cada una con `nombre`, `ruta` (relativa
  al slug), `roles` y los patrones de ruta que la marcan como actual. Reutiliza `ROLES_COCINA`, `ROLES_CAJA` y
  `ROLES_IMPRESORAS`, que ya existen; Sucursales, Menú y Modificadores son de `administrador_general`; Usuarios de los
  dos administradores; Agotados de los cuatro roles. Expone `seccionesVisibles(rol)` y
  `seccionActual(rutaRelativa)`, que devuelve el nombre de la sección o `null`. Cubre: RF-02, RF-03, RF-04
- **`MenuLateral.tsx`** + `MenuLateral.module.css` (nuevos). El botón «Abrir menú» con un SVG de tres líneas
  (`aria-hidden`), `aria-haspopup="dialog"` y `aria-expanded`. El `<dialog aria-label="Menú">` con el nombre del
  restaurante, un botón «Cerrar menú» (×) y un `<nav aria-label="Secciones">` con «Inicio», un `<hr>` y los
  `<Link>` visibles; el actual lleva `aria-current="page"`. Al abrir: `showModal()` y foco en «Cerrar menú». Al
  cerrar (×, evento `cancel` de Esc, clic cuyo `target` es el propio `<dialog>`, es decir el fondo, o clic en una
  opción): `close()` y foco de vuelta al botón. Al cambiar de ruta, el panel queda cerrado. Panel de
  `min(20rem, 85vw)` de ancho, a toda la altura, con `overflow-y: auto`; animación de entrada desde la izquierda
  desactivada con `prefers-reduced-motion: reduce`; colores sólo con las variables de tema.
  Cubre: RF-01, RF-02, RF-04, RF-05, RF-06, RF-07
- **`EncabezadoMarca.tsx`** (cambia). Nueva prop opcional `menu?: ReactNode` que se dibuja antes del logo, dentro del
  bloque de marca. Sin la prop, el encabezado queda igual que hoy. Cubre: RF-01
- **`MarcoRestaurante.tsx`** (cambia). Si hay sesión, pasa `<MenuLateral>` al encabezado con el slug, el nombre de la
  identidad y el rol de la sesión. Cubre: RF-01, RF-03
- **`InicioRestaurante.tsx`** (cambia). Quita el `<nav>` de botones y sus estilos; deja el título, el aviso de «sin
  sucursales» y el texto «Abre el menú para ver las secciones.». Cubre: RF-08
- **Ayudante de pruebas Playwright** `abrirSeccion(page, nombre)` en `apps/web/e2e/` y en `apps/web/e2e-stack/`:
  pulsa «Abrir menú» y luego el enlace de la sección dentro del panel. Las pruebas existentes que hacían clic en los
  botones de Inicio pasan a usarlo, y las que comprobaban que un botón no aparece para un rol lo comprueban con el
  panel abierto. Cubre: RF-02, RF-03, RF-05

## Datos

No hay datos nuevos ni cambios en el API. El rol sale de la sesión que ya existe (`useSesion`) y el nombre del
restaurante de la identidad que ya carga `DisenoRestaurante`. El panel no guarda estado entre pantallas: siempre
empieza cerrado.

## Manejo de errores

- Sin sesión, `MarcoRestaurante` no dibuja el menú (igual que hoy no dibuja el selector de sucursal); de todas
  formas `RutaProtegida` ya redirige al inicio de sesión.
- Un rol sin secciones visibles más allá de Inicio no es posible con los roles actuales; si ocurriera, el panel
  muestra sólo «Inicio».
- Una ruta que no corresponde a ninguna sección no marca ninguna opción; no es un error.
- Si el navegador no tuviera `showModal`, que en los navegadores actuales sí existe, el resto del portal sigue
  funcionando; en las pruebas de Vitest (jsdom), si `showModal` o `close` no existen, la configuración de pruebas los
  simula.

## Estrategia de pruebas

Los nombres de las pruebas llevan el RF calificado (`032/RF-NN: ...`).

**Vitest + Testing Library**

- `seccionesRestaurante.test.ts`: para cada rol, `seccionesVisibles` devuelve exactamente la lista y el orden de
  RF-03 (032/RF-02, 032/RF-03); `seccionActual` devuelve la sección correcta para cada ruta de RF-04, incluidas las
  subpantallas, y `null` para `elegir-sucursal` (032/RF-04).
- `MenuLateral.test.tsx`: el botón «Abrir menú» aparece con el panel cerrado (032/RF-01); al pulsarlo el panel
  muestra el nombre del restaurante, «Inicio» y las secciones del rol (032/RF-02); la opción de la ruta actual lleva
  `aria-current="page"` (032/RF-04); elegir una opción navega y cierra (032/RF-05); ×, Esc y clic en el fondo cierran
  sin navegar y devuelven el foco al botón (032/RF-06); al abrir, el foco está en «Cerrar menú» (032/RF-07).
- `MarcoRestaurante` / `EncabezadoMarca`: con sesión el botón está a la izquierda del logo; sin la prop `menu` el
  encabezado no cambia (032/RF-01).
- `InicioRestaurante.test.tsx`: muestra el título, el texto «Abre el menú para ver las secciones.» y el aviso de «sin
  sucursales» cuando aplica, y no contiene enlaces de secciones fuera del panel (032/RF-08). Las pruebas actuales que
  buscan los botones de Inicio se adaptan.
- La prueba existente `sinColoresLiterales.test.ts` cubre RNF-02.

**Playwright, suite simulada (`apps/web/e2e/`)**

- `menuLateral.spec.ts`: un administrador general abre el menú desde Inicio, va a Sucursales, vuelve a abrirlo y ve
  Sucursales marcada, y pasa a Usuarios sin volver a Inicio (032/RF-02, 032/RF-04, 032/RF-05); un cajero sólo ve
  Inicio, Agotados y Caja (032/RF-03); Esc y clic fuera cierran (032/RF-06); a 320 px de ancho el panel cabe sin
  desplazamiento horizontal (RNF-01).
- Las pruebas existentes de `e2e/` y `e2e-stack/` que navegaban con los botones de Inicio pasan a usar
  `abrirSeccion`.

**Suite completa (`apps/web/e2e-stack/`)**: sin pruebas nuevas; sólo la adaptación de la navegación. Se ejecuta en
la última aceptación.
