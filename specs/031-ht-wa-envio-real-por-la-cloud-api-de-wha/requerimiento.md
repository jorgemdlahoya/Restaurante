---
feature: 031-ht-wa-envio-real-por-la-cloud-api-de-wha
estado: borrador
---
# Requerimiento: HT-WA: envío real por la Cloud API de WhatsApp

## Contexto y propósito

Completa **HT-WA · Integración base WhatsApp Business** (E2, Must) de `docs/backlog/BACKLOG.md`, que quedó en progreso:
la recepción de mensajes (webhook, firma, ruteo por sucursal, idempotencia y sesión) se hizo en la feature 023, pero el
**envío** sigue simulado. Hoy:

- Los tres avisos que el negocio manda al cliente sin que éste haya escrito (el código de confirmación del pedido web,
  016; «tu orden está lista», 019/020; «tu pedido fue cancelado», 018) pasan por un enviador que sólo los registra en
  el log y los da por enviados.
- Las respuestas del bot de WhatsApp (023–027) se guardan en un buzón simulado con el JSON de la Cloud API.

Ningún cliente real recibe nada. Esta feature hace que los mensajes salgan de verdad por la **Cloud API de Meta**, desde
el número de WhatsApp de cada sucursal, para poder abrir con clientes reales.

Meta sólo permite mandar texto libre dentro de las 24 horas siguientes al último mensaje del cliente. Fuera de esa
ventana sólo admite **plantillas aprobadas**: el cliente web nunca escribió al negocio, así que los tres avisos se
mandan como plantillas (una de autenticación para el código y dos de utilidad). Las respuestas del bot sí pueden seguir
siendo texto, listas y botones, porque responden a un mensaje que el cliente acaba de enviar.

Decisiones del usuario durante el análisis:

- El trámite con Meta todavía no empieza (no hay WABA, números registrados ni plantillas). El sistema queda **listo**
  y el envío real se **enciende sólo cuando se configura el token** de acceso; sin él todo sigue simulado como hoy.
- Enfoque A: enviadores reales directos, sin cola ni reintentos. El resultado del envío sigue siendo inmediato, para que
  el tablero muestre «vocear al cliente» y la web permita pedir otro código igual que hoy.
- Los nombres de las plantillas son fijos (`codigo_pedido`, `orden_lista`, `pedido_cancelado`, idioma `es_MX`); el
  `.env` sólo necesita el token.
- El texto del código cambia al formato fijo de Meta para plantillas de autenticación (sólo el código y un botón
  «Copiar código»; ya no lleva el número de pedido ni el nombre del restaurante).
- Se entrega una **guía paso a paso** del trámite con Meta.

## Actores

- **Cliente**: persona que recibe por WhatsApp el código de su pedido web, los avisos de su pedido y las respuestas
  del bot, en el teléfono con el que pidió o escribió.
- **Caja**: marca pedidos como listos o los cancela; ve «vocear al cliente» cuando el aviso no salió.
- **Administrador del sistema** (quien opera el servidor): hace el trámite con Meta, da de alta el `PhoneNumberId` de
  cada sucursal y configura el token en el `.env`.
- **Meta (Cloud API de WhatsApp)**: recibe las peticiones de envío y entrega los mensajes. En las pruebas se simula.
- **Sistema**: decide si el envío es real o simulado y arma cada mensaje.

## Historias de usuario

### HU-01: Avisos al cliente por plantillas de WhatsApp
Como cliente quiero recibir de verdad por WhatsApp el código de mi pedido web y los avisos de que mi orden está lista o
fue cancelada, para confirmar mi pedido y saber cuándo recogerlo.

- **RF-01**: Cuando el sistema envíe el código de confirmación de un pedido web con el envío real activo, el sistema
  deberá enviar a la Cloud API, desde el `PhoneNumberId` de la sucursal del pedido y al teléfono del cliente, la
  plantilla `codigo_pedido` en idioma `es_MX` con el código como parámetro del cuerpo y como parámetro del botón
  «Copiar código».
- **RF-02**: Cuando Caja marque un pedido como listo y deba avisarse al cliente con el envío real activo, el sistema
  deberá enviar a la Cloud API, desde el `PhoneNumberId` de la sucursal del pedido, la plantilla `orden_lista` en
  idioma `es_MX` con el nombre del cliente y el número de pedido como parámetros del cuerpo, en ese orden.
- **RF-03**: Cuando Caja cancele un pedido y deba avisarse al cliente con el envío real activo, el sistema deberá
  enviar a la Cloud API, desde el `PhoneNumberId` de la sucursal del pedido, la plantilla `pedido_cancelado` en idioma
  `es_MX` con el número de pedido y el motivo como parámetros del cuerpo, en ese orden.
- **RF-04**: Cuando un parámetro de texto de una plantilla contenga saltos de línea, tabuladores o varios espacios
  seguidos, el sistema deberá reemplazar cada secuencia de ellos por un solo espacio y quitar los espacios de los
  extremos antes de enviarlo; al motivo de cancelación, además, deberá quitarle los puntos finales.
- **RF-05**: Si la sucursal del pedido no tiene `PhoneNumberId`, el sistema deberá dar el aviso por no enviado sin
  llamar a la Cloud API.
- **RF-06**: Si la Cloud API responde con un estado distinto de 2xx, responde sin un identificador de mensaje, no
  responde en 10 segundos o la conexión falla, el sistema deberá dar el aviso por no enviado: el código queda como no
  enviado con el mismo comportamiento de la feature 016, y el aviso de orden lista o de cancelación queda con
  `avisoEnviado` en `false` para que Caja vocee al cliente.
- **RF-07**: Mientras el cliente esté dado de baja de los avisos de la sucursal (023/RF-21), el sistema no deberá llamar
  a la Cloud API para los avisos de orden lista ni de cancelación, y deberá darlos por no enviados como hoy.

### HU-02: Respuestas del bot enviadas de verdad
Como cliente quiero recibir de verdad las respuestas del bot de WhatsApp (menú, carrito, cierre) para hacer mi pedido
desde el chat.

- **RF-08**: Cuando el bot genere una respuesta de texto, de lista o de botones con el envío real activo, el sistema
  deberá enviarla a la Cloud API desde el `PhoneNumberId` de la sucursal de la conversación, con el mismo JSON que hoy
  guarda el buzón simulado, y no deberá guardarla en el buzón.
- **RF-09**: Si el envío de una respuesta del bot falla (sucursal sin `PhoneNumberId`, estado distinto de 2xx,
  respuesta sin identificador de mensaje, sin respuesta en 10 segundos o fallo de conexión), el sistema deberá
  registrar en el log la sucursal, el teléfono enmascarado, el tipo de mensaje y, si Meta lo devolvió, su código de
  error numérico, y deberá seguir con la conversación sin propagar el error.

### HU-03: Encender el envío real con la configuración
Como administrador del sistema quiero encender el envío real sólo con poner el token de Meta en el `.env`, para tener
el sistema listo mientras hago el trámite y activarlo cuando termine, sin tocar código.

- **RF-10**: Si al arrancar existe la variable `WHATSAPP_ACCESS_TOKEN` con un valor no vacío, el sistema deberá usar el
  enviador de avisos y el mensajero del bot reales; si no existe o está vacía, deberá usar los simulados de hoy: los avisos
  quedan en el log y se dan por enviados, y las respuestas del bot se guardan en el buzón.
- **RF-11**: Cuando el sistema envíe un mensaje a la Cloud API, deberá hacer un `POST` a
  `https://graph.facebook.com/{versión}/{PhoneNumberId}/messages` con el encabezado
  `Authorization: Bearer {WHATSAPP_ACCESS_TOKEN}` y el teléfono del cliente sin el signo `+` en el campo `to`.

## Requisitos no funcionales

- **RNF-01**: El token de acceso nunca deberá aparecer en el repositorio, en un log ni en una respuesta del API
  (Art. 1.1, 1.2). En los logs de envío sólo deberán aparecer la sucursal, el teléfono enmascarado como en la
  feature 019, el tipo de mensaje y el código de error numérico de Meta; nunca el teléfono completo, el texto, el
  código de confirmación ni el cuerpo de la respuesta de Meta (Art. 1.5).
- **RNF-02**: Cada llamada a la Cloud API deberá terminar en 10 segundos como máximo, con validación TLS (Art. 1.3).
- **RNF-03**: El repositorio deberá incluir la guía `docs/guias/whatsapp-meta.md` con el trámite con Meta paso a paso
  (WABA, números por sucursal y su `PhoneNumberId`, webhook, las tres plantillas con su nombre, categoría, idioma y
  texto exacto, token permanente, `.env` y primera prueba), y `.env.example` deberá documentar
  `WHATSAPP_ACCESS_TOKEN` comentada, sin valor.
- **RNF-04**: Ninguna prueba automatizada deberá llamar a `graph.facebook.com`: la Cloud API se simula en las pruebas.

## Fuera de alcance

- Reintentos automáticos o cola de salida de mensajes (enfoque B descartado).
- Procesar los estados de entrega y lectura que Meta envía al webhook.
- Mensajes con fotos, documentos u otros adjuntos.
- Dar de alta o consultar plantillas desde el sistema; se hace en el administrador de Meta siguiendo la guía.
- El cálculo del costo mensual de mensajes (la guía indica dónde consultar los precios).
- La prueba con un número real de Meta, que hará el usuario cuando tenga la cuenta.

## Preguntas abiertas

- Ninguna
