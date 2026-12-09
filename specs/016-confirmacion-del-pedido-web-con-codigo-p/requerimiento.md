---
feature: 016-confirmacion-del-pedido-web-con-codigo-p
estado: borrador
---
# Requerimiento: Confirmación del pedido web con código por WhatsApp (WEB-03)

## Contexto y propósito

Con la 015 el cliente registra su pedido web, que queda en `PendienteConfirmacion` con el aviso "Muy pronto te
enviaremos un código por WhatsApp para confirmarlo". Esta feature implementa WEB-03 del backlog: al registrar, el
sistema envía al WhatsApp del cliente un código de 4 dígitos; el cliente lo captura en la web y el pedido pasa a
`Confirmada`. Así se comprueba que el número es suyo antes de que el restaurante prepare nada (el tablero de Caja y
Cocina, WEB-05, sólo mostrará pedidos `Confirmada`). Un pedido que nadie confirma expira a los 15 minutos.

La integración con WhatsApp Business (HT-WA) todavía no existe: no hay cuenta de Meta, números verificados ni
plantilla de autenticación aprobada. Por eso el envío va detrás de una interfaz intercambiable y hoy se usa un
enviador que **registra el mensaje** en el log; HT-WA añadirá el enviador real sin tocar el flujo.

Decisiones del usuario:
- **Envío intercambiable:** interfaz de envío con un enviador que registra el mensaje; el real llega con HT-WA.
- **Modo de pruebas (B):** con una variable de configuración del servidor (apagada por defecto), las respuestas
  incluyen el código y la página lo muestra ("Modo de pruebas: tu código es 1234") para poder probar de punta a punta;
  con el modo apagado el código nunca sale del servidor salvo por WhatsApp.
- **Intentos fallidos (C):** sin bloqueo por tiempo; tras 3 códigos incorrectos ese código deja de valer y hay que
  pedir otro (máximo 3 reenvíos por pedido). Sustituye el bloqueo de 15 minutos de P-20, que con la expiración del
  pedido a los 15 minutos equivalía a perder el pedido.
- **Arquitectura (B):** una verificación aparte, uno a uno con el pedido; el pedido sólo gana `Confirmar()` y
  `Expirar()`.

## Actores

- **Cliente**: quien registró el pedido web y tiene el WhatsApp que dejó en el formulario; sin cuenta ni sesión.
- **Sistema**: envía el código y expira los pedidos sin confirmar.

## Historias de usuario

### HU-01: Enviar el código al registrar
Como restaurante quiero que el sistema envíe un código al WhatsApp del cliente al registrar su pedido para comprobar que el número es suyo.

- **RF-01**: Cuando se registra un pedido web (015/RF-01), el sistema deberá generar un código aleatorio de exactamente 4 dígitos (0000–9999) con un generador criptográfico, guardar sólo su hash con su vencimiento a los 10 minutos (sin pasar de los 15 minutos desde el registro del pedido) y, una vez guardado el pedido, enviarlo por WhatsApp desde el número de la sucursal del pedido al teléfono del cliente con el texto "Tu código para confirmar el pedido #{número} en {restaurante} es {código}. Vence en 10 minutos.".
- **RF-02**: Si la petición de registro repite una clave de idempotencia ya registrada (015/RF-07), el sistema no deberá generar ni enviar otro código; la respuesta deberá indicar en `codigoEnviado` si el último envío llegó a hacerse y no deberá incluir `codigoPrueba`.
- **RF-03**: Si el envío falla, el sistema deberá conservar el pedido registrado, registrar el fallo en el log e indicarlo en la respuesta (`codigoEnviado: false`), sin descontar reenvíos.
- **RF-04**: Mientras el modo de pruebas esté activado en la configuración del servidor, el sistema deberá incluir el código en claro (`codigoPrueba`) en las respuestas que generan un código (registro y reenvío); con el modo apagado (valor por defecto) no deberá incluirlo nunca.

### HU-02: Confirmar el pedido con el código
Como cliente quiero escribir el código que me llegó para confirmar mi pedido.

- **RF-05**: Cuando cualquier persona envía a `POST /api/r/{slug}/s/{sucursal}/pedidos/{id}/confirmacion` el código vigente correcto de un pedido en `PendienteConfirmacion`, el sistema deberá pasar el pedido a `Confirmada` y responder 200 con su número y su estado; si el pedido ya está `Confirmada`, deberá responder 200 igual sin cambiar nada.
- **RF-06**: Si el código no tiene exactamente 4 dígitos, el sistema deberá responder 400 en `codigo` con "El código debe tener 4 dígitos" sin contar un intento.
- **RF-07**: Si el código es incorrecto, el sistema deberá contar el intento y responder 400 en `codigo` con "Código incorrecto. Te quedan {n} intentos" (`intentosRestantes`); al tercer intento fallido el código deberá quedar inválido y la respuesta deberá ser "Código incorrecto. Pide un código nuevo" con `intentosRestantes: 0`; mientras el código esté inválido, cualquier código deberá responderse 409 "Pide un código nuevo".
- **RF-08**: Si el código venció (más de 10 minutos desde que se generó), el sistema deberá responder 409 "Tu código venció. Pide uno nuevo" sin contar un intento.

### HU-03: Pedir otro código
Como cliente quiero pedir otro código si no me llegó, se venció o me equivoqué para poder confirmar mi pedido.

- **RF-09**: Cuando cualquier persona envía `POST /api/r/{slug}/s/{sucursal}/pedidos/{id}/codigo` para un pedido en `PendienteConfirmacion`, el sistema deberá generar un código nuevo (RF-01), invalidar el anterior, reiniciar los intentos a 3, enviarlo y responder 200 con `reenviosRestantes`, `codigoEnviado` y su vencimiento.
- **RF-10**: El sistema deberá permitir como máximo 3 reenvíos por pedido; un reenvío cuyo envío falla no deberá descontarse; sin reenvíos disponibles deberá responder 409 "Ya no puedes pedir más códigos para este pedido".
- **RF-11**: Si ya se enviaron con éxito 5 códigos a ese teléfono en la última hora dentro del restaurante (registro y reenvíos; los envíos fallidos no cuentan), el sistema deberá responder 429 "Demasiados códigos para este número. Inténtalo más tarde" al reenvío, y al registro de un pedido nuevo con ese teléfono, sin registrar ni enviar nada.

### HU-04: Expirar los pedidos sin confirmar
Como restaurante quiero que los pedidos sin confirmar caduquen para que no queden pendientes para siempre.

- **RF-12**: El sistema deberá pasar a `Expirada`, con un proceso en segundo plano que se ejecuta cada minuto, todo pedido web que siga en `PendienteConfirmacion` 15 minutos después de registrarse.
- **RF-13**: Si se intenta confirmar o pedir un código para un pedido que está `Expirada` o que lleva más de 15 minutos en `PendienteConfirmacion`, el sistema deberá responder 409 "Tu pedido expiró. Vuelve a hacerlo" (y pasarlo a `Expirada` si aún no lo estaba); si el pedido está en otro estado distinto de `PendienteConfirmacion` y `Confirmada`, 409 "Este pedido ya no se puede confirmar".
- **RF-14**: Si el pedido no existe, es de otra sucursal o de otro restaurante, el sistema deberá responder 404 "Pedido no encontrado" en confirmación, reenvío y consulta.

### HU-05: Pantalla de confirmación
Como cliente quiero confirmar mi pedido en la web justo después de enviarlo, y poder volver si recargo la página.

- **RF-15**: Cuando cualquier persona consulta `GET /api/r/{slug}/s/{sucursal}/pedidos/{id}`, el sistema deberá responder con el número, el estado (un pedido con más de 15 minutos en `PendienteConfirmacion` se responde como `Expirada` aunque el proceso de RF-12 aún no haya pasado), el total, los 4 últimos dígitos del teléfono y, si está en `PendienteConfirmacion`, el vencimiento del código, los intentos restantes, los reenvíos restantes y si el último envío falló; nunca el código ni el nombre o el teléfono completos.
- **RF-16**: Cuando el pedido se registra, la web deberá ir a `/r/{slug}/s/{sucursal}/pedido/{id}/confirmar` y mostrar "Pedido #{número} registrado", el total, "Te enviamos un código de 4 dígitos al WhatsApp terminado en {últimos 4}", un campo "Código" (numérico, `autocomplete="one-time-code"`), el botón "Confirmar pedido", el enlace "Reenviar código (te quedan {n})" y la línea "¿Tienes prisa? Escríbenos" con el WhatsApp de la sucursal; al recargar o volver a esa dirección deberá mostrar el estado actual del pedido.
- **RF-17**: La pantalla deberá mostrar junto al campo los errores de RF-06 a RF-08 y RF-10, RF-11 y RF-13; si el registro o el último reenvío no pudo enviarse, "No pudimos enviarte el código. Pide otro"; si hay `codigoPrueba`, "Modo de pruebas: tu código es {código}".
- **RF-18**: Cuando el pedido queda `Confirmada`, la pantalla deberá mostrar "¡Pedido #{número} confirmado!" y "Te avisaremos por WhatsApp cuando esté listo para recoger", sin campo de código; si está `Expirada`, "Tu pedido expiró. Vuelve a hacerlo" con el enlace "Ver el menú".

## Requisitos no funcionales

- **RNF-01**: El código se guarda sólo como hash (SHA-256 con sal aleatoria por código) y se compara en tiempo constante; nunca aparece en logs salvo en el mensaje que registra el enviador de pruebas.
- **RNF-02**: El conteo de intentos es seguro ante peticiones simultáneas: dos intentos concurrentes cuentan como dos (control de concurrencia optimista).
- **RNF-03**: Aislamiento (Art. 12.5): verificación, confirmación, reenvío y consulta sólo encuentran pedidos de la sucursal y del restaurante de la URL; el proceso de expiración recorre todos los restaurantes sin mezclar datos.
- **RNF-04**: El envío depende de una interfaz `IEnviadorWhatsApp` (número de la sucursal, teléfono del cliente, texto); el enviador de registro se elige por configuración y el real de Meta (HT-WA) se podrá añadir sin cambiar los casos de uso.
- **RNF-05**: La pantalla funciona en 1440 y 390 px y sólo usa variables de tema (Art. 15.3).

## Fuera de alcance

- Envío real por la Cloud API de WhatsApp, plantilla de autenticación y webhook (HT-WA).
- Mostrar los pedidos confirmados en Caja y Cocina, SignalR y alerta sonora (WEB-05).
- Aviso de "orden lista" (WEB-04) y cancelación (WEB-06).
- Bloqueo temporal de la captura tras intentos fallidos (sustituido por invalidar el código, decisión C).

## Preguntas abiertas

- Ninguna
