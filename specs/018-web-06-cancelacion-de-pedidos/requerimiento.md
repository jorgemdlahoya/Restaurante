---
feature: 018-web-06-cancelacion-de-pedidos
estado: borrador
---
# Requerimiento: WEB-06: Cancelación de Pedidos

## Contexto y propósito

Con la 017 los pedidos confirmados llegan a los tableros de Caja y Cocina y recorren el ciclo hasta `Entregada`,
pero nadie puede cancelar un pedido: si se agota un ingrediente, el cliente se arrepiente o el pedido está
duplicado, el pedido queda en el tablero para siempre. El estado `Cancelada` existe en el dominio, pero ninguna
transición lleva a él. El cliente tampoco puede retirar un pedido web que aún no confirmó; sólo puede dejar que
expire.

Esta feature implementa WEB-06 del backlog: Caja cancela pedidos `Confirmada` o `EnPreparacion` con un motivo, el
pedido sale de los tableros en tiempo real y el cliente recibe un WhatsApp con el motivo. El cliente puede cancelar
desde la página web de confirmación mientras su pedido siga pendiente.

Decisiones del usuario:
- **Pedido ya cobrado:** Caja puede cancelar un pedido aunque ya esté `Pagado`. El diálogo avisa que hay que
  devolver el dinero, y el pedido conserva la marca de pagado para saber que hubo devolución.
- **Motivo de lista fija:** "Se agotó un ingrediente", "El cliente lo pidió", "Pedido duplicado", "La sucursal no
  puede atenderlo" y "Otro". "Otro" exige un texto libre.

Propuestas aceptadas sin objeción (el usuario puede corregirlas al revisar):
- "Cancelar" está en la vista Caja para pedidos "Nuevo" (`Confirmada`) y "En preparación"; un pedido "Lista para
  entregar" ya no se cancela (RN-W6.1). Cocina no cancela.
- Si el WhatsApp al cliente no sale, la cancelación se mantiene y Caja ve un aviso con el teléfono del cliente
  para llamarle (RN-W6.4).
- El cliente cancela con un botón "Cancelar pedido" en la página de confirmación, con una pregunta de
  confirmación. Esa cancelación no envía WhatsApp ni avisa al tablero: el pedido pendiente aún no estaba en él.
- La página del cliente muestra "Pedido #N cancelado" cuando el pedido está cancelado, lo haya cancelado él o Caja.

Historias del backlog que implementa (Art. 14): **WEB-06** (CA1, CA2, RN-W6.1–RN-W6.4 completas; de CA3 sólo la
parte web: el botón "Cancelar pedido". El comando CANCELAR del chatbot queda para el canal WhatsApp).

## Actores

- **Cajero** (`cajero`): cancela pedidos desde la vista Caja de sus sucursales.
- **Administrador de sucursal** (`administrador_sucursal`): igual que el cajero, en sus sucursales.
- **Administrador general** (`administrador_general`): igual que el cajero, en cualquier sucursal activa de su
  restaurante.
- **Cliente**: cancela su pedido web desde el enlace privado de confirmación mientras siga pendiente.
- **Sistema**: avisa a los tableros y envía el WhatsApp de cancelación al cliente.

## Historias de usuario

### HU-01: Cancelar un pedido desde Caja
Como cajero quiero cancelar un pedido nuevo o en preparación indicando el motivo para que no se prepare ni se entregue y quede constancia de por qué.

- **RF-01**: Cuando la vista Caja muestra un pedido en `Confirmada` o `EnPreparacion`, el sistema deberá mostrar en su tarjeta el botón "Cancelar"; en un pedido `ListaParaEntrega` no deberá mostrarlo.
- **RF-02**: Cuando el usuario pulsa "Cancelar", el sistema deberá abrir el diálogo "Cancelar el pedido #N" con los motivos "Se agotó un ingrediente", "El cliente lo pidió", "Pedido duplicado", "La sucursal no puede atenderlo" y "Otro" (uno a elegir), un campo de texto que aparece sólo con "Otro", y los botones "Volver" y "Sí, cancelar pedido"; "Sí, cancelar pedido" deberá estar deshabilitado mientras no haya motivo elegido o, con "Otro", mientras el texto esté vacío.
- **RF-03**: Si el pedido ya está pagado, el diálogo deberá mostrar "⚠ Este pedido ya se cobró: devuelve {total} al cliente." con el total en el formato de moneda del tablero.
- **RF-04**: Cuando un usuario autorizado envía `POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/cancelacion` con un motivo válido sobre un pedido `Confirmada` o `EnPreparacion` de esa sucursal, el sistema deberá pasarlo a `Cancelada`, guardar fecha y hora de la cancelación, el usuario que canceló y el texto del motivo (el de la lista, o el texto libre con "Otro"), conservar `Pagado` tal como estaba y responder `{ id, estado, pagado, avisoEnviado }`.
- **RF-05**: Si el pedido está en `ListaParaEntrega`, `Entregada`, `Cancelada`, `Expirada` o `PendienteConfirmacion`, el sistema deberá rechazar la cancelación con 400 "El pedido no se puede pasar de {estado} a Cancelada" sin modificar el pedido.
- **RF-06**: Si el motivo falta o no es de la lista, o es "Otro" con el texto vacío, sólo con espacios o de más de 200 caracteres, el sistema deberá rechazar la cancelación con 400 sin modificar el pedido.
- **RF-07**: Si quien cancela no tiene el rol `cajero`, `administrador_sucursal` o `administrador_general`, el sistema deberá responder 403, y sin sesión 401; el cocinero no deberá ver el botón "Cancelar" en ninguna vista.
- **RF-08**: Si el pedido no existe, es de otra sucursal o el usuario no tiene acceso a la sucursal de la ruta (regla de 017/RF-03), el sistema deberá responder 404 sin revelar si el pedido existe; si el guardado choca dos veces seguidas con otro cambio del mismo pedido, deberá responder 409 "El pedido cambió. Actualiza el tablero".
- **RF-09**: Cuando un pedido se cancela desde Caja, el sistema deberá avisar a los tableros de la sucursal, y el pedido deberá desaparecer de las vistas Caja y Cocina abiertas sin recargar la página.

### HU-02: Avisar al cliente de la cancelación
Como cajero quiero que el cliente reciba un WhatsApp con el motivo de la cancelación, y saber si no le llegó, para que nunca se quede esperando un pedido que no va a salir.

- **RF-10**: Cuando un pedido se cancela desde Caja, el sistema deberá enviar, después de guardar la cancelación, el WhatsApp "Tu pedido #{numero} fue cancelado. Motivo: {motivo}." desde el número de WhatsApp de la sucursal al teléfono del cliente, y responder `avisoEnviado: true` si el envío se aceptó.
- **RF-11**: Si el envío del WhatsApp falla o lanza un error, el sistema deberá mantener la cancelación, registrar el fallo sólo con el id del pedido y responder `avisoEnviado: false`.
- **RF-12**: Cuando la cancelación termina bien, la vista Caja deberá cerrar el diálogo y mostrar un aviso que se cierra con "✕": "Pedido #N cancelado. Se avisó al cliente." si `avisoEnviado` es verdadero, o "Pedido #N cancelado. No se pudo avisar al cliente: llámale al {teléfono}." si es falso.
- **RF-13**: Si el servidor rechaza la cancelación, la vista Caja deberá cerrar el diálogo, mostrar el mensaje del error en la tarjeta del pedido y volver a pedir la lista del tablero.

### HU-03: El cliente cancela su pedido antes de confirmarlo
Como cliente quiero cancelar mi pedido web antes de confirmarlo para no dejar un pedido que ya no quiero.

- **RF-14**: Cuando la página de confirmación muestra un pedido `PendienteConfirmacion` no vencido, el sistema deberá mostrar el botón "Cancelar pedido" debajo de "Reenviar código" y, al pulsarlo, preguntar "¿Seguro que quieres cancelar el pedido #N?" con los botones "Sí, cancelar" y "Volver".
- **RF-15**: Cuando el cliente envía `POST /api/r/{slug}/s/{sucursal}/pedidos/{id}/cancelacion` sobre su pedido `PendienteConfirmacion` no vencido, el sistema deberá pasarlo a `Cancelada` con fecha y hora, sin usuario y con el motivo "Cancelado por el cliente", sin enviar WhatsApp ni avisar a los tableros, y la página deberá mostrar "Pedido #N cancelado" sin el formulario de código ni los botones de reenviar y cancelar.
- **RF-16**: Si el pedido del cliente ya no está pendiente, el sistema deberá rechazar la cancelación con 409, como hoy la confirmación y el reenvío: "Tu pedido expiró. Vuelve a hacerlo" si está expirado o vencido (un pendiente vencido se marca `Expirada`), o "Este pedido ya no se puede cancelar" en cualquier otro estado, sin cancelarlo; la página deberá volver a pedir el pedido y mostrar su estado real.
- **RF-17**: Cuando la página de confirmación carga un pedido en `Cancelada`, el sistema deberá mostrar "Pedido #N cancelado" en lugar de "Este pedido ya no se puede confirmar".
- **RF-18**: Si se intenta confirmar un pedido cancelado o reenviar su código, el sistema deberá rechazarlo con 409 "Este pedido ya no se puede confirmar" sin cambiar el pedido ni enviar WhatsApp.

## Requisitos no funcionales

- **RNF-01**: Un pedido cancelado desde Caja deberá desaparecer de los tableros conectados de su sucursal en menos de 2 segundos en condiciones normales de red, como los demás cambios de la 017.
- **RNF-02**: Ni los avisos en tiempo real ni los registros del servidor deberán llevar datos del cliente (nombre, teléfono) ni el texto del WhatsApp; sólo el id del pedido (Art. 1.5).
- **RNF-03**: Un fallo del envío de WhatsApp no deberá deshacer la cancelación ni producir un 500.
- **RNF-04**: El diálogo de cancelación y el botón del cliente deberán poder usarse en tableta (≥ 768 px), escritorio y móvil (390 px), con botones de al menos 44 px de alto, foco dentro del diálogo mientras está abierto y sólo variables de tema (Art. 15.3).
- **RNF-05**: Dos cancelaciones o una cancelación y otra acción a la vez sobre el mismo pedido (también el cliente cancelando mientras confirma) no deberán dejarlo en un estado incoherente ni producir un 500: el segundo recibe 400 o 409.

## Fuera de alcance

- El comando CANCELAR del chatbot de WhatsApp (CA3, canal E2).
- Marcar como cancelado un ticket ya impreso en cocina (no hay impresión todavía).
- La lista de baja (opt-out) de WhatsApp (P-43): hoy sólo se trata el fallo de envío.
- Que Cocina cancele pedidos.
- La devolución automática del dinero o un registro de devoluciones: la devolución se hace en persona y queda
  reflejada por `Cancelada` + `Pagado`.
- Un historial o informe de pedidos cancelados.
- Deshacer una cancelación.

## Preguntas abiertas

- Ninguna
