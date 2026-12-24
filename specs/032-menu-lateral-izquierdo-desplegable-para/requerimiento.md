---
feature: 032-menu-lateral-izquierdo-desplegable-para
estado: borrador
---
# Requerimiento: Menú lateral izquierdo desplegable para las opciones del portal del restaurante

## Contexto y propósito

Hoy la pantalla **Inicio** del portal del restaurante (`/r/<slug>/inicio`) muestra las secciones (Sucursales, Menú,
Modificadores, Agotados, Cocina, Caja, Impresoras, Usuarios) como una fila de botones grandes. Para pasar de una
sección a otra hay que volver a Inicio.

El usuario pidió un menú como el de GitHub: un botón con tres líneas horizontales a la izquierda del encabezado que,
al pulsarlo, abre un panel lateral desde la izquierda con las opciones. Así se cambia de sección desde cualquier
pantalla, también en el celular, sin regresar a Inicio.

Decisiones del usuario durante el análisis (sobre una maqueta interactiva):

- El menú está en **todas las pantallas con sesión del restaurante**, no sólo en Inicio.
- **Inicio deja de mostrar los botones**: las secciones quedan sólo en el menú lateral.
- Enfoque A: un panel propio sobre el elemento `<dialog>` del navegador, sin librerías nuevas.
- La barra superior conserva el selector de sucursal, el saludo y «Cerrar sesión».

Es un cambio sólo de la interfaz web: no cambia el backend ni los permisos. Cada pantalla ya comprueba el rol por su
cuenta (Art. 9), así que mostrar u ocultar una opción no da ni quita acceso.

## Actores

- **Administrador general**: gestiona sucursales, menú, modificadores, usuarios e impresoras, y ve los tableros.
- **Administrador de sucursal**: gestiona agotados, impresoras y personal de su sucursal, y ve los tableros.
- **Cajero**: usa el tablero de Caja y consulta los agotados.
- **Cocinero**: usa el tablero de Cocina y consulta los agotados.
- **Sistema**: el portal web del restaurante.

## Historias de usuario

### HU-01: Navegar por las secciones con un menú lateral
Como usuario del restaurante quiero abrir un menú lateral desde cualquier pantalla para cambiar de sección sin
volver a Inicio.

- **RF-01**: Cuando un usuario con sesión abra cualquier pantalla con sesión del portal del restaurante, el sistema
  deberá mostrar en el encabezado, a la izquierda del logo, un botón con el icono de tres líneas horizontales y el
  nombre accesible «Abrir menú», con el panel cerrado.
- **RF-02**: Cuando el usuario pulse el botón «Abrir menú», el sistema deberá abrir un panel lateral desde el borde
  izquierdo, por encima de la pantalla y con el fondo oscurecido, que muestre el nombre del restaurante, la opción
  «Inicio», una línea divisoria y, debajo, las secciones permitidas a su rol en este orden: Sucursales, Menú,
  Modificadores, Agotados, Cocina, Caja, Impresoras, Usuarios.
- **RF-03**: Cuando el sistema muestre el panel, el sistema deberá incluir sólo las secciones que permite el rol del
  usuario:
  - `administrador_general`: Sucursales, Menú, Modificadores, Agotados, Cocina, Caja, Impresoras y Usuarios.
  - `administrador_sucursal`: Agotados, Cocina, Caja, Impresoras y Usuarios.
  - `cajero`: Agotados y Caja.
  - `cocinero`: Agotados y Cocina.
- **RF-04**: Mientras el usuario esté en una pantalla que pertenece a una sección, el sistema deberá marcar esa
  opción del panel como la actual (resaltada y con `aria-current="page"`), también en sus subpantallas:
  - Inicio: `inicio`.
  - Sucursales: `sucursales` y `sucursales/<sucursal>`.
  - Menú: `menu/categorias`, `menu/categorias/<id>/platillos`, `menu/platillos/<id>/variantes` y
    `menu/platillos/<id>/modificadores`.
  - Modificadores: `menu/modificadores` y `menu/modificadores/<id>/opciones`.
  - Agotados: `disponibilidad`; Cocina: `tablero/cocina`; Caja: `tablero/caja`; Impresoras: `impresoras`;
    Usuarios: `usuarios`.
  En cualquier otra pantalla con sesión (como `elegir-sucursal`), ninguna opción se marca.
- **RF-05**: Cuando el usuario elija una opción del panel, el sistema deberá llevarlo a esa pantalla y cerrar el
  panel.
- **RF-06**: Cuando el usuario pulse el botón «Cerrar menú» (×), pulse la tecla Esc o haga clic fuera del panel, el
  sistema deberá cerrar el panel sin cambiar de pantalla y devolver el foco al botón «Abrir menú».
- **RF-07**: Mientras el panel esté abierto, el sistema deberá mantener el foco del teclado dentro del panel, empezando
  por el botón «Cerrar menú», e impedir la interacción con la pantalla de fondo.

### HU-02: Inicio sin botones de secciones
Como usuario del restaurante quiero una pantalla de Inicio limpia, ya que las secciones están en el menú lateral.

- **RF-08**: Cuando el usuario abra Inicio, el sistema deberá mostrar el título «Inicio», el aviso de que no tiene
  sucursales activas cuando aplique (como hoy) y el texto «Abre el menú para ver las secciones.», sin los botones de
  secciones.

## Requisitos no funcionales

- **RNF-01**: El sistema deberá mostrar el panel completo dentro de la pantalla desde 320 px de ancho, sin
  desplazamiento horizontal; si las opciones no caben a lo alto, el panel deberá desplazarse por dentro.
- **RNF-02**: El sistema deberá dibujar el botón y el panel con las variables de tema del restaurante, sin colores
  literales en los componentes (Art. 15).
- **RNF-03**: El sistema deberá ofrecer áreas de toque de al menos 44 × 44 px en el botón «Abrir menú», el botón
  «Cerrar menú» y cada opción del panel.
- **RNF-04**: Si el usuario tiene activada la preferencia de reducir movimiento, el sistema deberá abrir y cerrar el
  panel sin animación.
- **RNF-05**: El sistema no deberá agregar dependencias nuevas al frontend.

## Fuera de alcance

- El portal de plataforma (`/plataforma/...`).
- Las páginas públicas para clientes (directorio, menú de la sucursal, pedido, confirmación, aviso de privacidad) y la
  pantalla de inicio de sesión.
- La app Android.
- Cambios en el backend, en los permisos o en las rutas.
- Un menú fijo siempre visible en pantallas grandes (enfoque C, descartado).

## Preguntas abiertas

- Ninguna
