---
feature: 023-us-01-consultar-el-menu-por-whatsapp
estado: borrador
---
# Requerimiento: US-01: Consultar el menú por WhatsApp

## Contexto y propósito

Abrir el canal de pedidos por WhatsApp (épica E2). Un cliente escribe al número de WhatsApp de una sucursal y el
bot le responde con la bienvenida, el enlace al Aviso de Privacidad y el menú de esa sucursal en dos pasos con
listas interactivas: categorías y luego platillos con su precio; al elegir un platillo recibe su descripción e
ingredientes. Sólo se muestra lo que la sucursal tiene a la venta, con los precios actuales. El cliente puede
escribir «BAJA» para dejar de recibir avisos del negocio.

Hoy el sistema no recibe mensajes de WhatsApp y los envía de forma simulada (sólo quedan en el log). Todavía no hay
cuenta de WhatsApp Business ni credenciales de la Cloud API de Meta, así que esta feature incluye la base mínima para
**recibir** mensajes (lo que el backlog llama HT-WA: webhook, firma, ruteo por sucursal, idempotencia y sesión) y deja
los mensajes que el bot responde en un **buzón simulado** con el mismo formato de la Cloud API. Cuando exista la
cuenta, sólo se sustituye la pieza que envía.

La aceptación se hace con pruebas automáticas (que mandan mensajes firmados como los de Meta y leen el buzón) y con
ejemplos en un archivo `.http`; no hay pantalla de simulador de chat.

## Actores

- **Cliente**: persona que escribe por WhatsApp al número de una sucursal. Se identifica por su teléfono.
- **Meta (Cloud API de WhatsApp)**: entrega los mensajes del cliente al webhook. En esta feature se simula en las
  pruebas.
- **Caja / Cocina**: personal de la sucursal; ve en el tablero si un aviso al cliente no salió.
- **Sistema**: procesa los mensajes recibidos y genera las respuestas del bot.

## Historias de usuario

### HU-01: Recepción de mensajes de WhatsApp
Como negocio quiero recibir de forma segura los mensajes que los clientes escriben a los números de mis sucursales
para poder atenderlos con el bot sin perder ni repetir ninguno.

- **RF-01**: Cuando Meta solicite la verificación del webhook (`GET` con `hub.mode=subscribe`, `hub.verify_token` y
  `hub.challenge`) con el token de verificación configurado, el sistema deberá responder 200 con el valor de
  `hub.challenge` como texto; con cualquier otro token o modo deberá responder 403.
- **RF-02**: Si una notificación del webhook (`POST`) llega sin el encabezado `X-Hub-Signature-256` o con una firma
  que no corresponde al HMAC-SHA256 del cuerpo recibido con el secreto de la app, el sistema deberá responder 401 y no
  guardar nada.
- **RF-03**: Cuando llegue una notificación con firma válida, el sistema deberá guardar cada mensaje del cliente que
  contenga en la bandeja de entrada y responder 200 sin esperar a procesarlos; las notificaciones sin mensajes (p. ej.
  estados de entrega) se responden 200 sin guardar nada.
- **RF-04**: Si llega de nuevo un mensaje cuyo identificador de WhatsApp ya está en la bandeja, el sistema deberá
  ignorarlo y responder 200 igual que la primera vez.
- **RF-05**: Si el mensaje va dirigido a un `phone_number_id` que no pertenece a ninguna sucursal, el sistema deberá
  ignorarlo y registrar en el log sólo el `phone_number_id` y el identificador del mensaje.
- **RF-06**: Cuando el sistema guarde un mensaje, deberá normalizar el teléfono del remitente (`wa_id`) a E.164
  mexicano: `521` + 10 dígitos y `52` + 10 dígitos se guardan como `+52` + 10 dígitos; si el remitente no es un número
  mexicano válido, deberá ignorar el mensaje y registrarlo en el log sin el teléfono.
- **RF-07**: Mientras haya mensajes pendientes en la bandeja, el sistema deberá procesarlos en segundo plano en el
  orden en que el cliente los envió dentro de cada conversación (un mensaje no se procesa mientras otro anterior de la
  misma conversación siga pendiente); si el procesamiento de un mensaje falla, deberá reintentarlo hasta 3 veces en
  total y después marcarlo como fallido, y continuar con los siguientes.
- **RF-08**: Si el token de verificación o el secreto de la app no están configurados, el sistema deberá responder 404
  en las dos operaciones del webhook y avisarlo una vez en el log al arrancar.

### HU-02: Bienvenida y categorías del menú
Como cliente quiero que al escribirle a la sucursal el bot me salude y me muestre las categorías del menú para elegir
qué ver.

- **RF-09**: Cuando el cliente escriba a una sucursal abierta y no tenga una conversación vigente, o escriba un saludo
  o «MENÚ» (sin importar mayúsculas, acentos ni signos), el sistema deberá responder con la bienvenida —que incluye el
  nombre del restaurante, el de la sucursal y el enlace al Aviso de Privacidad del restaurante— y la lista de categorías
  que tienen al menos un platillo a la venta en esa sucursal, en el orden del menú.
- **RF-10**: Si hay más de 10 categorías a la venta, el sistema deberá paginarlas: la primera página muestra 9 y la
  fila «Ver más ▸»; en las siguientes, si quedan 9 o menos se muestran todas y «⬅ Volver al inicio», y si quedan más
  se muestran 8, «Ver más ▸» y «⬅ Volver al inicio». Con 10 o menos se muestran todas sin filas de navegación.
- **RF-11**: Si la sucursal está fuera de su horario (sin el margen de cierre de los pedidos web) cuando el cliente
  pide el menú o elige algo de una lista, el sistema deberá responder «Estamos cerrados, abrimos {día} a las {hora}.»
  (o «Estamos cerrados por el momento.» si no hay próxima apertura) en lugar del menú.
- **RF-12**: Si la sucursal está inactiva, el sistema deberá responder «Esta sucursal no está recibiendo pedidos por
  ahora.» a cualquier mensaje salvo «BAJA».
- **RF-13**: Si, dentro de una conversación vigente, el cliente escribe un texto no reconocido o envía un tipo de
  mensaje que el bot no maneja (imagen, audio, ubicación, etc.), el sistema deberá responder un mensaje de ayuda que
  liste los comandos «MENÚ» y «BAJA».
- **RF-14**: Cuando pasen 30 minutos sin mensajes del cliente, el sistema deberá dar por terminada su conversación, de
  modo que su siguiente mensaje de texto se atienda como el primero (RF-09); si en cambio toca una opción de una lista
  o un botón anterior, se atiende esa opción (RF-15 a RF-18) y empieza una conversación nueva.

### HU-03: Platillos y detalle
Como cliente quiero ver los platillos de una categoría con su precio y el detalle de un platillo para decidir qué
pedir.

- **RF-15**: Cuando el cliente elija una categoría, el sistema deberá responder con la lista de sus platillos a la
  venta en esa sucursal, en el orden del menú; cada fila lleva como título el nombre corto para WhatsApp del platillo
  (o su nombre recortado con «…» a 24 caracteres) y como descripción `"$85.00 · <descripción>"` —o
  `"Desde $85.00 · <descripción>"` si tiene varias variantes a la venta— recortada a 72 caracteres.
- **RF-16**: La lista de platillos deberá incluir siempre la fila «⬅ Volver a categorías»; en cada página, si quedan
  9 platillos o menos se muestran todos, y si quedan más se muestran 8 y «Ver más ▸».
- **RF-17**: Cuando el cliente elija un platillo, el sistema deberá responder con su nombre completo, su descripción
  completa, sus ingredientes incluidos y su precio (o el precio de cada variante a la venta), seguido de los botones
  «Ver platillos» (vuelve a la lista de su categoría) y «Ver categorías».
- **RF-18**: Si el cliente elige una categoría o un platillo que ya no está a la venta en la sucursal, el sistema
  deberá responder «Eso ya no está disponible.» seguido de la lista de categorías.
- **RF-19**: Cuando el sistema arme una lista o botones, deberá respetar los límites de WhatsApp: máximo 10 filas por
  lista, título de fila de 24 caracteres, descripción de fila de 72, texto del botón de la lista de 20 y título de
  botón de respuesta de 20, sin partir un carácter compuesto (p. ej. un emoji).

### HU-04: Baja de avisos
Como cliente quiero escribir «BAJA» para que el negocio deje de enviarme avisos de esa sucursal.

- **RF-20**: Cuando el cliente escriba «BAJA» (sin importar mayúsculas, acentos ni signos), el sistema deberá
  registrar la baja de avisos para ese teléfono en esa sucursal, terminar su conversación y responder «Listo, ya no te
  enviaremos avisos de esta sucursal. Si vuelves a escribirnos para hacer un pedido, los reactivaremos.».
- **RF-21**: Mientras el teléfono del pedido tenga la baja activa en su sucursal, el sistema no deberá enviar el aviso
  «orden lista» al marcar el pedido como listo y deberá marcarlo como aviso no enviado, para que Caja vocee al
  cliente, aunque el pedido se haya hecho antes de la baja.
- **RF-22**: Mientras el teléfono del pedido tenga la baja activa en su sucursal, el sistema no deberá enviar el aviso
  de cancelación al cancelar el pedido desde Caja y deberá responder que el aviso no se envió.
- **RF-23**: Cuando se registre un pedido web con el Aviso de Privacidad aceptado, el sistema deberá quitar la baja de
  avisos de ese teléfono en esa sucursal; el código de confirmación del pedido web se envía siempre, con o sin baja.

### HU-05: Buzón simulado de mensajes del bot
Como equipo de desarrollo quiero que las respuestas del bot queden en un buzón consultable en modo de pruebas para
verificar el canal sin una cuenta de Meta.

- **RF-24**: Cuando el bot responda al cliente, el sistema deberá guardar cada mensaje en el buzón simulado con la
  sucursal, el teléfono del cliente, la fecha y el contenido con el formato de mensaje de la Cloud API (texto, lista
  interactiva o botones de respuesta).
- **RF-25**: Mientras `WHATSAPP_MODO_PRUEBAS` sea `true`, el sistema deberá exponer la consulta de los mensajes del
  buzón de un teléfono, del más antiguo al más reciente; con cualquier otro valor deberá responder 404.
- **RF-26**: Cuando un mensaje del buzón tenga más de 24 horas, el sistema deberá borrarlo.

## Requisitos no funcionales

- **RNF-01**: El log nunca deberá contener el teléfono completo del cliente ni el texto de sus mensajes ni de las
  respuestas (Constitución Art. 1.5); el teléfono, si aparece, va enmascarado como en la feature 019.
- **RNF-02**: El webhook deberá responder sin procesar los mensajes (sólo validar y guardar), y un mensaje guardado
  deberá recibir respuesta en el buzón en menos de 5 segundos en condiciones normales.
- **RNF-03**: El menú del bot deberá leerse de la base de datos en cada consulta, sin caché, de modo que un cambio de
  precio o de disponibilidad hecho en el backoffice se refleje en la siguiente respuesta.
- **RNF-04**: El token de verificación y el secreto de la app se leen de variables de entorno y nunca se guardan en el
  repositorio (Constitución, cero secretos).

## Fuera de alcance

- Envío real por la Cloud API de Meta, plantillas aprobadas y estimación de costos (cuando exista la cuenta).
- Carrito, cantidades, variantes y modificadores en el chat, y el comando «CANCELAR» (US-02a, US-02b).
- Reactivar los avisos al hacer un pedido por WhatsApp (US-03, cuando el pedido por chat exista).
- Catálogo de WhatsApp Business (se usan listas interactivas, P-07).
- Pantalla de simulador de chat.
- Mensajes que el negocio envía hoy por `IEnviadorWhatsApp` (código, orden lista, cancelación): siguen en el log
  simulado actual; no pasan al buzón.

## Preguntas abiertas

- Ninguna
