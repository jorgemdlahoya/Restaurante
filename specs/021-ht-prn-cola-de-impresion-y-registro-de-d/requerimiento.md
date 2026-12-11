---
feature: 021-ht-prn-cola-de-impresion-y-registro-de-d
estado: borrador
---
# Requerimiento: HT-PRN: Cola de impresión y registro de dispositivos

## Contexto y propósito

Las sucursales imprimirán sus tickets con **un teléfono Android y una impresora térmica Bluetooth** (P-47, P-48).
Hoy un pedido pasa a `Confirmada` (016) y aparece en los tableros (017), pero nada queda registrado para imprimir:
si el teléfono se desconecta, los pedidos que entren mientras tanto se pierden para la impresión, y si hubiera dos
teléfonos, ambos imprimirían el mismo ticket.

Esta feature es el habilitador técnico HT-PRN: el registro de los teléfonos de cada sucursal y una **cola de
impresión** persistente. Al confirmarse un pedido se crea un trabajo por estación (Mostrador, Cocina); el teléfono
consulta sus trabajos, **reclama** uno (sólo un teléfono puede ganarlo), avisa si lo imprimió o falló, y recibe un
aviso en tiempo real cuando hay trabajo nuevo. Los teléfonos que se desconectan recuperan lo pendiente al volver.

La app Android (PRN-03a/b) y el contenido del ticket (PRN-01) todavía no existen: aquí el teléfono se simula
llamando a la API, y el trabajo sólo identifica pedido y estación. PRN-01 le añadirá el texto del ticket.

Decisiones del usuario:
- **Identificación del teléfono (opción A):** el administrador da de alta el teléfono en el backoffice y el sistema
  le muestra **una sola vez** un código de vinculación, que se captura en la app y queda como credencial propia del
  teléfono, revocable sin afectar a ninguna persona. El teléfono nunca guarda la contraseña de un usuario.
- **Cuántos tickets por pedido (P-48):** se crean trabajos sólo para las estaciones que atiende al menos un teléfono
  activo de la sucursal. Teléfono en ambas estaciones → 2 tickets; sólo en Cocina → 1; sin teléfonos → ninguno. No
  hay un ajuste aparte por sucursal.

Propuestas sin objeción (el usuario puede corregirlas al revisar):
- En la interfaz el teléfono se llama **"impresora"** (es lo que la sucursal reconoce); en el código,
  `DispositivoImpresion`.
- Un reclamo que no recibe resultado en **2 minutos** vence y el trabajo vuelve a estar disponible (un teléfono que se
  apagó a medio imprimir no deja el ticket atascado).
- Un trabajo `Fallido` vuelve a estar disponible para reintentarse; cada reclamo cuenta un intento.
- El aviso en tiempo real es un empujón: si se pierde, el teléfono encuentra el trabajo al consultar la cola. La cola
  en la base de datos es la fuente de verdad.
- Los trabajos se calculan con los teléfonos activos **al confirmar**; dar de alta un teléfono después no crea
  trabajos de pedidos ya confirmados.

Historias del backlog que implementa (Art. 14): **HT-PRN** completa (entidades `PrintJob` y `PrintDevice`, ruteo por
estación P-18, un equipo por sucursal P-48, outbox, consulta de pendientes y `ack` con token por dispositivo, hub
que avisa sólo a los dispositivos de la sucursal).

## Actores

- **Administrador de sucursal** (`administrador_sucursal`) y **administrador general** (`administrador_general`):
  dan de alta, editan, regeneran el código y dan de baja las impresoras de sus sucursales.
- **Teléfono de impresión** (dispositivo, sin usuario): consulta, reclama y confirma trabajos con su código de
  vinculación; en esta feature lo simulan las pruebas.
- **Cliente web**: al confirmar su pedido con el código de WhatsApp (016) origina los trabajos.
- **Cajero** y **cocinero**: no gestionan impresoras.

## Historias de usuario

### HU-01: Registro de las impresoras de la sucursal
Como administrador de sucursal quiero registrar los teléfonos de impresión de mi sucursal para que sólo ellos puedan
tomar los tickets de mis pedidos.

- **RF-01**: Cuando un administrador consulte `GET /api/r/{slug}/s/{sucursal}/impresoras`, el sistema deberá
  responder 200 con las impresoras activas de esa sucursal (id, nombre, ancho de papel y estaciones), ordenadas por
  nombre sin distinguir mayúsculas.
- **RF-02**: Cuando un administrador dé de alta una impresora con `POST /api/r/{slug}/s/{sucursal}/impresoras`
  (nombre, ancho `58` u `80` —`58` si se omite— y estaciones `Mostrador` y/o `Cocina`), el sistema deberá guardarla
  y responder 201 con sus datos y un `codigoVinculacion` que no vuelve a aparecer en ninguna otra respuesta.
- **RF-03**: Si el nombre queda vacío o pasa de 60 caracteres tras recortar espacios, el ancho no es `58` ni `80`, o
  no hay ninguna estación válida, el sistema deberá responder 400 `ProblemDetails` "Datos inválidos" con el error de
  cada campo y no guardar nada; si otra impresora activa de la sucursal ya tiene ese nombre (sin distinguir
  mayúsculas), deberá responder 409 "Ya existe una impresora con ese nombre en la sucursal.".
- **RF-04**: Cuando un administrador edite una impresora con `PUT /api/r/{slug}/s/{sucursal}/impresoras/{id}`, el
  sistema deberá actualizar nombre, ancho y estaciones con las validaciones de RF-03, responder 200 con sus datos y
  conservar su código de vinculación.
- **RF-05**: Cuando un administrador regenere el código con
  `POST /api/r/{slug}/s/{sucursal}/impresoras/{id}/codigo`, el sistema deberá responder 200 con un
  `codigoVinculacion` nuevo y, desde ese momento, rechazar el anterior.
- **RF-06**: Cuando un administrador dé de baja una impresora con `DELETE /api/r/{slug}/s/{sucursal}/impresoras/{id}`,
  el sistema deberá marcarla como borrada (borrado lógico, Art. 13), responder 204, quitarla de la lista y, desde ese
  momento, rechazar su código.
- **RF-07**: El código de vinculación deberá generarse con 32 bytes aleatorios criptográficamente seguros codificados
  en base64url sin relleno (43 caracteres); el sistema deberá guardar sólo su huella SHA-256 y nunca escribir el
  código en la base de datos ni en los logs.
- **RF-08**: Si quien llama no tiene sesión, el sistema deberá responder 401; si su rol es `cajero` o `cocinero`,
  403; si la sucursal o la impresora son de otra sucursal o de otro restaurante, o la impresora está dada de baja,
  404.
- **RF-09**: Cuando un administrador abra `/r/{slug}/impresoras`, la interfaz deberá mostrar el selector de sucursal,
  la lista de impresoras (nombre, ancho y estaciones), el formulario para agregar o editar, y las acciones
  "Regenerar código" y "Dar de baja" con confirmación; tras el alta o la regeneración deberá mostrar el código en un
  diálogo con el botón "Copiar" y el aviso "Cópialo ahora en la app de impresión: no se volverá a mostrar.". La
  pantalla de inicio deberá ofrecer el enlace "Impresoras" sólo a los dos roles de administrador.

### HU-02: Trabajos de impresión al confirmar un pedido
Como sucursal quiero que cada pedido confirmado deje un trabajo de impresión por estación para que ningún ticket se
pierda aunque el teléfono esté desconectado.

- **RF-10**: Cuando un pedido pase a `Confirmada`, el sistema deberá crear, en la misma transacción que guarda la
  confirmación, un trabajo de impresión `Pendiente` por cada estación (`Mostrador`, `Cocina`) que atienda al menos
  una impresora activa de la sucursal del pedido, con el pedido, la estación, 0 intentos y la fecha de creación.
- **RF-11**: Si ninguna impresora activa atiende una estación, el sistema no deberá crear trabajo para esa estación;
  si la sucursal no tiene impresoras activas, no deberá crear ninguno, y la confirmación deberá responder igual que
  en 016.
- **RF-12**: Si la petición no cambia el pedido (ya estaba `Confirmada`), el sistema no deberá crear trabajos; nunca
  deberá existir más de un trabajo por pedido y estación.

### HU-03: El teléfono toma y confirma sus trabajos
Como teléfono de impresión quiero recibir los trabajos de mis estaciones, reclamarlos y avisar el resultado para
imprimir cada ticket una sola vez, también después de una desconexión.

- **RF-13**: El sistema deberá exigir el código de vinculación en la cabecera `X-Codigo-Dispositivo` en toda petición
  a `/api/r/{slug}/s/{sucursal}/impresion/…`; si falta, o no corresponde a una impresora activa de esa sucursal, o la
  petición sólo trae un token de usuario, deberá responder 401 "Dispositivo no autorizado" sin indicar el motivo. El
  código no deberá dar acceso a ningún otro endpoint.
- **RF-14**: Cuando el teléfono consulte `GET /api/r/{slug}/s/{sucursal}/impresion/trabajos`, el sistema deberá
  responder 200 con los trabajos disponibles de las estaciones que atiende —`Pendiente`, `Fallido`, o `Enviado` con un
  reclamo de hace más de 2 minutos—, del más antiguo al más reciente, cada uno con id, id del pedido, número de
  orden, estación, estado e intentos.
- **RF-15**: Cuando el teléfono reclame un trabajo disponible con
  `POST /api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/reclamo`, el sistema deberá pasarlo a `Enviado` a nombre de
  ese teléfono con la hora del reclamo, sumar 1 a sus intentos y responder 200 con el trabajo; si ese mismo teléfono
  ya lo tiene `Enviado`, deberá responder 200 sin cambios.
- **RF-16**: Si el trabajo ya está `Impreso`, o lo tiene `Enviado` otro teléfono con un reclamo vigente, o dos
  reclamos llegan a la vez y el otro ganó, el sistema deberá responder 409 "El trabajo ya lo tomó otro dispositivo." y
  no cambiarlo; dos reclamos simultáneos nunca deberán quedar ambos aceptados.
- **RF-17**: Cuando el teléfono que tiene el trabajo `Enviado` informe el resultado con
  `POST /api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/resultado` (`{ "impreso": true|false }`), el sistema deberá
  pasarlo a `Impreso` o a `Fallido` y responder 200; repetir el mismo resultado deberá responder 200 sin cambios; si
  el trabajo no está `Enviado` a nombre de ese teléfono, deberá responder 409 "El trabajo no está reclamado por este
  dispositivo." y no cambiarlo.
- **RF-18**: Si el trabajo es de otra sucursal o de otro restaurante, o de una estación que el teléfono no atiende, el
  sistema deberá responder 404 al reclamarlo o al informar su resultado.
- **RF-19**: Cuando se creen trabajos por una confirmación (RF-10), el sistema deberá emitir, después de guardar, el
  evento `NuevoPedidoGuardado` con `{ pedidoId }` por el hub `/api/r/{slug}/s/{sucursal}/impresion/tiempo-real` sólo
  a los teléfonos conectados de esa sucursal; el hub deberá exigir el código de RF-13 y rechazar la conexión sin él.
- **RF-20**: Si el aviso en tiempo real falla, el sistema deberá registrar una advertencia sólo con el id del pedido y
  responder la confirmación igual que en 016; los trabajos quedan en la cola.

## Requisitos no funcionales

- **RNF-01**: El reclamo deberá ser atómico en la base de datos (control de concurrencia optimista con `xmin`, como
  en el resto del sistema): entre peticiones concurrentes sólo una gana.
- **RNF-02**: Ningún log deberá contener el código de vinculación ni datos del cliente (Art. 1.5); los registros de
  impresión identifican sólo ids.
- **RNF-03**: Las pruebas de aislamiento del Art. 12.5 deberán cubrir impresoras y trabajos: el restaurante A no ve
  ni modifica los del B, y la sucursal A no ve ni modifica los de la B (404).
- **RNF-04**: Los endpoints nuevos deberán aparecer en el OpenAPI y en un archivo `.http` de ejemplo (Art. 5), y los
  términos nuevos en el glosario.

## Fuera de alcance

- El contenido del ticket (texto, ESC/POS, uso del ancho de papel): PRN-01.
- La app Android, el Bluetooth, el segundo plano, las alertas sonoras y el registro de fallos de hardware: PRN-03a/b.
- La reimpresión desde los tableros: PRN-04.
- Ver la cola de impresión o el último contacto de cada teléfono desde el backoffice.
- Limpiar o archivar trabajos antiguos.
- Crear trabajos para pedidos confirmados antes de dar de alta una impresora.
- Pedidos del chatbot de WhatsApp: cuando US-03 los confirme, usarán la misma creación de trabajos.

## Preguntas abiertas

- Ninguna
