---
feature: 030-prn-04-reimpresion-de-tickets
estado: borrador
---
# Requerimiento: PRN-04: reimpresión de tickets

## Contexto y propósito

Implementa **PRN-04 · Reimpresión de tickets** (E4, Should, 2 SP) de `docs/backlog/BACKLOG.md`, agregada por la
decisión **P-22** (botón «Reimprimir» con leyenda REIMPRESIÓN).

Durante el servicio un ticket puede perderse, mancharse o no salir del todo. Hoy no hay forma de volver a pedirlo: el
teléfono sólo reintenta los trabajos que quedaron `Fallido` (028/029), y un ticket que sí salió pero se perdió no tiene
reposición. Esta feature añade un botón «Reimprimir» en el tablero de Caja y en el de Cocina (WEB-05, feature 017),
para que el personal reponga el ticket sin detener la cocina ni dejar al cliente sin su cuenta.

Una reimpresión es un **trabajo de impresión nuevo**, marcado como reimpresión, que el teléfono de la sucursal imprime
como cualquier otro (cola de la feature 021, ticket de la 022). El ticket reimpreso es idéntico al original salvo una
línea «REIMPRESIÓN» con la fecha y la hora de la reimpresión, y queda registrado quién la pidió, cuándo y para qué
estación.

Decisiones del usuario durante el análisis:

- Sólo se reimprimen los pedidos que están en el tablero (Confirmada, En preparación, Lista para entrega); un pedido
  Entregado, Cancelado o Expirado no.
- En Caja el botón deja elegir la estación (Mostrador o Cocina); en Cocina reimprime directamente la comanda de Cocina,
  sin elegir. Esto concreta el CA1 del backlog («permite elegir la estación») para cada tablero.
- Si para ese pedido y esa estación ya hay un ticket esperando (pendiente, en impresión o fallido), no se crea otro.
- La reimpresión es otro trabajo de impresión en la cola existente; la app Android no cambia.

Esta feature cambia una garantía de la 021: la **021/RF-12** («nunca deberá existir más de un trabajo por pedido y
estación») pasa a valer para los trabajos **originales**; además puede haber reimpresiones, con a lo sumo un trabajo
esperando por pedido y estación (RF-09, RF-10).

## Actores

- **Cajero** (`cajero`): usa el tablero de Caja; reimprime el ticket de Mostrador o el de Cocina.
- **Cocinero** (`cocinero`): usa el tablero de Cocina; reimprime sólo la comanda de Cocina.
- **Administrador general** (`administrador_general`) y **administrador de sucursal** (`administrador_sucursal`):
  pueden usar ambos tableros, con las mismas opciones que el cajero.
- **Teléfono de impresión** (app Android de 028/029): reclama e imprime el trabajo de reimpresión como cualquier otro.

## Historias de usuario

### HU-01: Reimprimir desde Caja
Como cajero quiero reimprimir el ticket de Mostrador o el de Cocina de un pedido del tablero de Caja para reponer la
cuenta del cliente o la comanda que se perdió, se manchó o no salió.

- **RF-01**: Cuando un cajero, un administrador general o un administrador de sucursal pida la reimpresión de un
  pedido `Confirmada`, `EnPreparacion` o `ListaParaEntrega` de la sucursal del contexto para la estación `Mostrador` o
  `Cocina`, el sistema deberá crear un trabajo de impresión `Pendiente` de ese pedido y esa estación, marcado como
  reimpresión, y responder 200 con el identificador del trabajo, el del pedido y la estación.
- **RF-02**: Si el pedido no existe en el restaurante y la sucursal del contexto, el sistema deberá responder 404 con
  un `ProblemDetails`, sin crear ningún trabajo.
- **RF-03**: Si el pedido está `PendienteConfirmacion`, `Entregada`, `Expirada` o `Cancelada`, el sistema deberá
  responder 400 con un `ProblemDetails` cuyo detalle sea «Este pedido ya no se puede reimprimir», sin crear ningún
  trabajo.
- **RF-04**: Si la estación falta o no es `Mostrador` ni `Cocina`, el sistema deberá responder 400 con un
  `ValidationProblemDetails` que indique el campo `estacion`, sin crear ningún trabajo.
- **RF-05**: Si para ese pedido y esa estación existe un trabajo `Pendiente` o `Enviado` (con el reclamo vigente o
  vencido), el sistema deberá responder 409 con un `ProblemDetails` cuyo detalle sea «Ya hay un ticket de {Mostrador |
  Cocina} esperando impresión», sin crear ningún trabajo.
- **RF-06**: Si para ese pedido y esa estación existe un trabajo `Fallido`, el sistema deberá responder 409 con un
  `ProblemDetails` cuyo detalle sea «El ticket de {Mostrador | Cocina} falló: reintenta desde el teléfono de
  impresión», sin crear ningún trabajo.
- **RF-07**: Si ninguna impresora activa de la sucursal atiende esa estación, el sistema deberá responder 409 con un
  `ProblemDetails` cuyo detalle sea «No hay una impresora activa para {Mostrador | Cocina} en esta sucursal», sin crear
  ningún trabajo.
- **RF-08**: Cuando se cree un trabajo de reimpresión, el sistema deberá, después de guardarlo, avisar a los teléfonos
  conectados de la sucursal igual que con un pedido nuevo (021/RF-19); si el aviso falla, el sistema deberá registrarlo
  y responder igual que en RF-01.
- **RF-09**: Si llegan a la vez dos peticiones de reimpresión del mismo pedido y la misma estación, el sistema deberá
  crear un solo trabajo y responder a la otra 409 como en RF-05.
- **RF-10**: El sistema deberá permitir a lo sumo un trabajo original (no reimpresión) por pedido y estación, y a lo
  sumo un trabajo `Pendiente`, `Enviado` o `Fallido` por pedido y estación, contando originales y reimpresiones.
- **RF-11**: Cuando el cajero pulse «Reimprimir» en un pedido del tablero de Caja, el sistema deberá mostrar la
  pregunta «¿Qué ticket reimprimir?» con las opciones «Mostrador», «Cocina» y «Cancelar»; al elegir una estación deberá
  pedir la reimpresión de esa estación y, con «Cancelar», cerrar la pregunta sin pedir nada.
- **RF-12**: Cuando la reimpresión pedida desde un tablero se cree, el sistema deberá mostrar en ese pedido el aviso
  «Reimpresión enviada a {Mostrador | Cocina}».
- **RF-13**: Si la reimpresión pedida desde un tablero es rechazada, el sistema deberá mostrar en ese pedido el detalle
  del `ProblemDetails` recibido (RF-03, RF-05, RF-06, RF-07), o un mensaje genérico si la respuesta no trae detalle.
- **RF-14**: Mientras una petición de reimpresión de un pedido esté en curso, el sistema deberá mantener desactivados
  el botón «Reimprimir» y las opciones de estación de ese pedido.

### HU-02: Reimprimir desde Cocina
Como cocinero quiero reimprimir la comanda de un pedido del tablero de Cocina con un solo toque para reponerla sin
salir de mi tablero.

- **RF-15**: Cuando un cocinero pida la reimpresión de un pedido para la estación `Cocina`, el sistema deberá
  atenderla con las mismas reglas que RF-01 a RF-10.
- **RF-16**: Si un cocinero pide la reimpresión para la estación `Mostrador`, el sistema deberá responder 403 con un
  `ProblemDetails`, sin crear ningún trabajo.
- **RF-17**: Cuando el cocinero pulse «Reimprimir» en un pedido del tablero de Cocina, el sistema deberá pedir la
  reimpresión de la estación `Cocina` sin mostrar ninguna pregunta, y mostrar el resultado como en RF-12 a RF-14.

### HU-03: Ticket reimpreso y registro
Como encargado de la sucursal quiero que el ticket reimpreso se distinga del original y que quede registro de cada
reimpresión para evitar confusiones en cocina y saber quién pidió cada copia.

- **RF-18**: Cuando el teléfono reclame un trabajo de reimpresión, el sistema deberá generar el ticket con el mismo
  contenido que el original de esa estación (022) más una línea centrada «REIMPRESIÓN dd/MM/yyyy HH:mm», justo después
  de la línea de la estación («MOSTRADOR» o «COCINA»), con la fecha y la hora de creación del trabajo en la zona
  horaria de la sucursal.
- **RF-19**: Cuando el teléfono reclame un trabajo original, el sistema deberá generar el ticket sin la línea de
  reimpresión, igual que en la 022.
- **RF-20**: Cuando se cree un trabajo de reimpresión, el sistema deberá guardar en él que es reimpresión, el
  identificador del usuario que la pidió y la fecha y hora de creación, y registrar en el log el identificador del
  pedido, la estación y el identificador del usuario, sin nombre ni teléfono del cliente.

## Requisitos no funcionales

- **RNF-01**: El aislamiento por restaurante y por sucursal (Art. 12) deberá cumplirse: un usuario del restaurante A no
  podrá reimprimir pedidos del B, ni uno de la sucursal A pedidos de la B; ambos casos responden 404.
- **RNF-02**: El endpoint deberá documentarse en Swagger (Art. 5) con sus respuestas 200, 400, 401, 403, 404 y 409.
- **RNF-03**: El esquema deberá cambiar sólo mediante una migración de EF Core (Art. 10.1); los trabajos existentes
  quedan como originales.
- **RNF-04**: La app Android de 028/029 no deberá necesitar cambios: el trabajo de reimpresión se lista, se reclama y se
  informa con los mismos endpoints y el mismo formato que un trabajo original.
- **RNF-05**: Ningún log, mensaje ni ticket nuevo deberá exponer secretos, tokens ni datos del cliente distintos de los
  que ya imprime el ticket original (Art. 1).

## Fuera de alcance

- Reimprimir pedidos que no están en el tablero (Entregada, Cancelada, Expirada) o buscar pedidos cerrados.
- Una pantalla para consultar el registro de reimpresiones; el registro queda en la base de datos y en el log.
- Elegir una impresora concreta: la reimpresión va a la estación, y la imprime el teléfono que la reclame.
- Reintentar desde el tablero un trabajo `Fallido`; sigue haciéndose desde el teléfono (028/029).
- Cambios en la app Android.
- Límite de reimpresiones por pedido: sólo se limita a una esperando a la vez por estación.

## Preguntas abiertas

- Ninguna
