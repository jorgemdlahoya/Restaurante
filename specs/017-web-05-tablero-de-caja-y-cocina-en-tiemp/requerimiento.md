---
feature: 017-web-05-tablero-de-caja-y-cocina-en-tiemp
estado: borrador
---
# Requerimiento: WEB-05: Tablero de Caja y Cocina en tiempo real

## Contexto y propósito

Con la 016 el cliente confirma su pedido web con el código de WhatsApp y el pedido queda en `Confirmada`, pero
nadie en la sucursal lo ve: no existe ninguna pantalla de pedidos en el backoffice. Esta feature implementa WEB-05
del backlog: un tablero en tiempo real con dos vistas, **Cocina** (preparar) y **Caja** (cobrar y entregar), que
recibe los pedidos confirmados de la sucursal sin recargar la página y avisa con un sonido cuando llega uno nuevo.

El backlog reparte las acciones del tablero con otras historias: "Lista" pertenece a WEB-04 (que además avisa al
cliente por WhatsApp) y "Cancelar" a WEB-06. Sin "Lista" ningún pedido podría llegar a `Entregada`, así que esta
feature lleva el ciclo completo en el tablero salvo la cancelación.

Decisiones del usuario:
- **Alcance (A):** Cocina marca "Iniciar preparación" y "Lista"; Caja marca "Pagado" y "Entregada". "Lista" sólo
  cambia el estado: el aviso por WhatsApp lo añade WEB-04 cuando exista HT-WA. Cancelar queda entero para WEB-06.
- **Pago antes de entregar:** "Entregada" no se puede marcar mientras el pedido no esté "Pagado".
- **Tiempo real con SignalR:** el servidor avisa a los tableros de la sucursal cuando un pedido cambia y la pantalla
  vuelve a pedir la lista.

Propuestas aceptadas sin objeción (el usuario puede corregirlas al revisar):
- "Pagado" pide confirmación y no se puede deshacer en esta feature.
- El tablero muestra todos los pedidos activos sin importar su fecha; un pedido olvidado de ayer sigue visible.
- Entregados, cancelados y expirados salen del tablero; no hay historial en esta feature.
- Los navegadores sólo reproducen sonido después de una interacción: el tablero ofrece "Activar sonido".
- Los administradores general y de sucursal también pueden ver y usar las dos vistas.

Historias del backlog que implementa (Art. 14): **WEB-05**, y la transición a `ListaParaEntrega` de **WEB-04** sin
su notificación. El canal WhatsApp (E2) aún no crea pedidos; el tablero los trata igual que los web y muestra el
canal de origen.

## Actores

- **Cocinero** (`cocinero`): usa la vista Cocina de sus sucursales.
- **Cajero** (`cajero`): usa la vista Caja de sus sucursales.
- **Administrador de sucursal** (`administrador_sucursal`): usa las dos vistas en sus sucursales.
- **Administrador general** (`administrador_general`): usa las dos vistas en cualquier sucursal activa de su
  restaurante.
- **Sistema**: avisa en tiempo real a los tableros cuando un pedido de la sucursal cambia.

## Historias de usuario

### HU-01: Ver los pedidos en Cocina
Como cocinero quiero ver los pedidos confirmados y en preparación de mi sucursal con todo su detalle para saber qué preparar y en qué orden.

- **RF-01**: Cuando un usuario autorizado consulta `GET /api/r/{slug}/s/{sucursal}/tablero/cocina`, el sistema deberá devolver los pedidos de esa sucursal en `Confirmada` o `EnPreparacion`, de cualquier fecha, ordenados del más antiguo al más nuevo por fecha de creación, cada uno con id, número, canal, estado, fecha de creación y sus líneas (cantidad, nombre del platillo, nombre de la variante y, por cada opción elegida, el nombre del grupo y el de la opción, en el orden en que se guardaron).
- **RF-02**: El sistema deberá permitir el tablero de Cocina (consulta y acciones de HU-02) sólo a los roles `cocinero`, `administrador_sucursal` y `administrador_general`; a otro rol deberá responderle 403, y sin sesión 401.
- **RF-03**: Si la sucursal de la ruta no existe en el restaurante o el usuario no tiene acceso a ella (regla vigente de 004/RF-15: el administrador general accede a todas; los demás roles, sólo a sus sucursales asignadas y activas), o el pedido pertenece a otro restaurante o a otra sucursal, el sistema deberá responder 404 en todas las consultas y acciones del tablero, sin revelar si el pedido existe.
- **RF-04**: Cuando un usuario abre la vista Cocina (`/r/{slug}/tablero/cocina`), la pantalla deberá mostrar cada pedido como una tarjeta con "#{número}", la hora de creación (HH:mm, hora de la sucursal), el canal ("Web" o "WhatsApp"), los minutos transcurridos desde la creación ("hace {n} min"), el estado ("Nuevo" para `Confirmada`, "En preparación" para `EnPreparacion`) y cada línea como "{cantidad} × {platillo} {variante}" con sus opciones debajo como "{grupo}: {opción}"; sin pedidos deberá mostrar "No hay pedidos por preparar".
- **RF-05**: Si el usuario tiene acceso a más de una sucursal, cada vista del tablero deberá mostrar un selector de sucursal y recordar en la sesión del navegador la última elegida; con una sola sucursal deberá abrirla directamente sin selector.

### HU-02: Preparar los pedidos
Como cocinero quiero marcar cuándo empiezo un pedido y cuándo está listo para que Caja sepa en qué va cada uno.

- **RF-06**: Cuando un usuario autorizado envía `POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/preparacion` para un pedido en `Confirmada`, el sistema deberá pasarlo a `EnPreparacion` y responder 200 con el id y el nuevo estado; si ya está en `EnPreparacion`, deberá responder 200 igual sin cambiar nada.
- **RF-07**: Cuando un usuario autorizado envía `POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/lista` para un pedido en `EnPreparacion`, el sistema deberá pasarlo a `ListaParaEntrega` y responder 200 con el id y el nuevo estado; si ya está en `ListaParaEntrega`, deberá responder 200 igual sin cambiar nada. No deberá enviar ningún mensaje al cliente (eso lo añade WEB-04).
- **RF-08**: Si el pedido está en un estado desde el que la transición no se permite (p. ej. "Lista" sobre un pedido `Confirmada`, o cualquier acción sobre uno `PendienteConfirmacion`, `Entregada`, `Cancelada` o `Expirada`), el sistema deberá responder 400 con "El pedido no se puede pasar de {estado actual} a {estado pedido}" usando los nombres visibles de los estados, sin cambiar nada.
- **RF-09**: Cuando el usuario pulsa "Iniciar preparación" en una tarjeta `Confirmada` o "Lista" en una tarjeta `EnPreparacion`, la pantalla deberá enviar la acción, deshabilitar el botón mientras espera y, al terminar, actualizar el tablero; el pedido marcado "Lista" deberá salir de la vista Cocina. Si la acción falla, deberá mostrar el mensaje del servidor en la tarjeta y volver a cargar el tablero.

### HU-03: Ver los pedidos en Caja
Como cajero quiero ver los pedidos activos de mi sucursal con su total y si ya están pagados para cobrarlos y entregarlos.

- **RF-10**: Cuando un usuario autorizado consulta `GET /api/r/{slug}/s/{sucursal}/tablero/caja`, el sistema deberá devolver los pedidos de esa sucursal en `Confirmada`, `EnPreparacion` o `ListaParaEntrega`, de cualquier fecha, ordenados del más antiguo al más nuevo por fecha de creación, cada uno con id, número, canal, estado, fecha de creación, nombre y teléfono del cliente, total, si está pagado y la fecha del pago.
- **RF-11**: El sistema deberá permitir el tablero de Caja (consulta y acciones de HU-04) sólo a los roles `cajero`, `administrador_sucursal` y `administrador_general`; a otro rol deberá responderle 403, y sin sesión 401.
- **RF-12**: Cuando un usuario abre la vista Caja (`/r/{slug}/tablero/caja`), la pantalla deberá mostrar cada pedido con "#{número}", la hora de creación, el canal, el nombre y el teléfono del cliente, el total con formato de moneda, el estado ("Nuevo", "En preparación" o "Lista para entregar") y una marca "Pagado" o "Por cobrar"; sin pedidos deberá mostrar "No hay pedidos activos".

### HU-04: Cobrar y entregar
Como cajero quiero marcar que cobré un pedido y que lo entregué para cerrar su ciclo sin entregar nada sin cobrar.

- **RF-13**: Cuando un usuario autorizado envía `POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/pago` para un pedido en `Confirmada`, `EnPreparacion` o `ListaParaEntrega` sin pagar, el sistema deberá marcarlo pagado con la fecha y hora del servidor y responder 200 con el id, el estado, `pagado: true` y la fecha del pago; si ya está pagado, deberá responder 200 igual sin cambiar la fecha. En cualquier otro estado deberá responder 400 con "Este pedido ya no se puede cobrar".
- **RF-14**: Cuando un usuario autorizado envía `POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/entrega` para un pedido en `ListaParaEntrega` y pagado, el sistema deberá pasarlo a `Entregada` y responder 200 con el id y el nuevo estado; si ya está en `Entregada`, deberá responder 200 igual sin cambiar nada.
- **RF-15**: Si el pedido está en `ListaParaEntrega` pero no está pagado, el sistema deberá responder 400 con "Cobra el pedido antes de entregarlo" sin cambiar nada; desde otro estado deberá aplicar RF-08.
- **RF-16**: Cuando el usuario pulsa "Pagado", la pantalla deberá pedir confirmación ("¿Confirmas que cobraste el pedido #{número} por {total}?" con "Sí, cobrado" y "Cancelar") y sólo al aceptar enviar la acción; la marca deberá cambiar a "Pagado" y el botón desaparecer. No deberá haber forma de desmarcarlo.
- **RF-17**: La pantalla deberá mostrar "Entregada" habilitado sólo en pedidos `ListaParaEntrega` pagados; en un pedido `ListaParaEntrega` sin pagar deberá mostrarlo deshabilitado con el texto "Cobra antes de entregar". Al marcarlo, el pedido deberá salir de la vista Caja. Si una acción falla, deberá mostrar el mensaje del servidor en el pedido y volver a cargar el tablero.

### HU-05: Actualización en tiempo real y alerta sonora
Como personal de la sucursal quiero que los pedidos aparezcan y cambien solos en el tablero, con un sonido al llegar uno nuevo, para no tener que recargar ni vigilar la pantalla.

- **RF-18**: Cuando un pedido de una sucursal pasa a `Confirmada`, `EnPreparacion`, `ListaParaEntrega` o `Entregada`, o se marca pagado, el sistema deberá avisar, después de guardar el cambio, a todos los tableros conectados de esa sucursal (y sólo de esa sucursal) con el id del pedido y el tipo de cambio (`nuevo` cuando pasa a `Confirmada`; `actualizado` en los demás casos).
- **RF-19**: El sistema deberá aceptar la conexión de tiempo real sólo a usuarios autenticados con un rol de los tableros (RF-02 o RF-11) y unirlos sólo a sucursales de su restaurante a las que tienen acceso según RF-03; una petición de unirse a otra sucursal deberá rechazarse sin unir la conexión.
- **RF-20**: Si el aviso en tiempo real falla, el sistema deberá conservar el cambio del pedido, responder a la acción con normalidad y registrar el fallo en el log sin datos del cliente.
- **RF-21**: Cuando el tablero recibe un aviso, la pantalla deberá volver a cargar la lista de la vista abierta sin recargar la página; cuando se recupera la conexión tras perderla, también deberá volver a cargarla; mientras la conexión esté caída deberá mostrar "Sin conexión en tiempo real. Reconectando…".
- **RF-22**: Cuando llega un aviso `nuevo` y el sonido está activado, la pantalla deberá reproducir una alerta sonora; al abrir el tablero el sonido deberá estar desactivado con un botón "Activar sonido", que tras pulsarlo cambie a "Silenciar", y la elección deberá recordarse en la sesión del navegador.
- **RF-23**: La página de inicio del backoffice deberá mostrar el enlace "Cocina" a los roles de RF-02 y "Caja" a los roles de RF-11.

## Requisitos no funcionales

- **RNF-01**: Un cambio de pedido deberá verse en los tableros conectados de su sucursal en menos de 2 segundos en condiciones normales de red.
- **RNF-02**: La conexión de tiempo real deberá pasar por el mismo origen y proxy que la API (`/api/…`), con el token de la sesión, sin abrir puertos nuevos ni relajar CORS (Art. 1.4).
- **RNF-03**: Los avisos en tiempo real no deberán llevar datos del cliente (nombre, teléfono); sólo id del pedido y tipo de cambio.
- **RNF-04**: Las dos vistas deberán poder usarse en tableta (≥ 768 px) y escritorio, con botones de acción de al menos 44 px de alto, y usar sólo variables de tema (Art. 15.3).
- **RNF-05**: Dos usuarios que actúan a la vez sobre el mismo pedido no deberán dejarlo en un estado incoherente: el segundo recibe el resultado idempotente o el error de RF-08/RF-15, nunca un 500.

## Fuera de alcance

- Cancelar pedidos (WEB-06) y el aviso por WhatsApp de "Lista" (WEB-04).
- Desmarcar "Pagado", formas de pago, cambio o propinas.
- Historial o búsqueda de pedidos entregados, cancelados o expirados.
- Impresión de tickets (E4) y reimpresión (PRN-04).
- Varias instancias de la API (sin *backplane* de SignalR); se despliega una sola.
- Creación de pedidos por WhatsApp (E2); el tablero sólo los mostrará cuando existan.

## Preguntas abiertas

- Ninguna
