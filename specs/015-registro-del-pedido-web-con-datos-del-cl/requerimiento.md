---
feature: 015-registro-del-pedido-web-con-datos-del-cl
estado: borrador
---
# Requerimiento: Registro del pedido web con datos del cliente y consentimiento (WEB-02b)

## Contexto y propósito

Con la 012 y la 013 el cliente arma en la web un pedido por líneas (platillo, variante, opciones y
cantidad) y lo revisa en "Tu pedido", que hasta ahora sólo le sugiere pedir por WhatsApp. Esta feature
implementa la segunda mitad de WEB-02 del backlog (la primera, el aviso de privacidad, fue la 014): el
cliente deja su nombre y su WhatsApp, acepta el aviso de privacidad y **registra el pedido**.

El servidor nunca confía en el navegador (RN-W1b.4): recalcula variantes, opciones, reglas de los grupos y
precios con los datos actuales, y si algo cambió respecto a lo que vio el cliente responde 409 con el detalle
para que lo confirme de nuevo (P-31). El pedido es el modelo común de ambos canales (Modelo de pedido
unificado del backlog): número diario por sucursal, canal, estados y una copia (snapshot) del nombre y del
precio de cada línea. Las reglas de validación y precio viven en el dominio para que el chatbot (US-03) las
reutilice (P-13).

Decisiones del usuario:
- **Sin WEB-03 todavía (A):** el pedido queda en `PendienteConfirmacion` y el cliente ve "Pedido #N
  registrado" con un aviso de que pronto recibirá un código por WhatsApp y el WhatsApp de la sucursal; WEB-03
  añadirá el código, su captura y la expiración.
- **Cierre de la sucursal (A):** se aceptan pedidos hasta **30 minutos** después del cierre (RN-S4: un
  pedido iniciado antes del cierre puede terminarse); después, 409 "Estamos cerrados, abrimos …".
- **Arquitectura (A):** agregado `Pedido` y servicio de dominio de validación y precio compartible.

## Actores

- **Cliente**: cualquier persona, sin cuenta ni sesión, con un pedido armado en una sucursal activa.

## Historias de usuario

### HU-01: Registrar el pedido
Como cliente quiero enviar mi pedido con mi nombre y mi WhatsApp para que el restaurante lo reciba.

- **RF-01**: Cuando cualquier persona, sin autenticarse, envía a `POST /api/r/{slug}/s/{sucursal}/pedidos` su nombre, su teléfono, `consentimiento: true`, las líneas (variante, opciones, cantidad y el precio unitario que vio), el total que vio y una clave de idempotencia, el sistema deberá registrar el pedido en estado `PendienteConfirmacion` con canal `Web` y responder 201 con su identificador, su número, su estado y su total.
- **RF-02**: El sistema deberá responder 400 con el error en su campo si el nombre, tras recortar espacios, tiene menos de 3 o más de 80 caracteres o contiene caracteres distintos de letras (con acentos y ñ), espacios, apóstrofo y guion; si el teléfono no tiene exactamente 10 dígitos (se admiten espacios, guiones y paréntesis, que se descartan); si no hay líneas, si alguna cantidad no está entre 1 y 99, o si dos líneas tienen la misma variante y las mismas opciones.
- **RF-03**: El sistema deberá guardar el teléfono en formato E.164 de México (`+52` seguido de los 10 dígitos) y el nombre recortado.
- **RF-04**: El sistema deberá recalcular cada línea con los datos actuales: la variante debe estar ofrecida en la sucursal (010/RF-06), las opciones deben pertenecer a grupos visibles que apliquen a esa variante (013) y cumplir su mínimo y su máximo, y el precio unitario es el de la variante más los costos extra de las opciones; el total es la suma de precio unitario × cantidad, nunca el que envía el navegador.
- **RF-05**: El sistema deberá guardar en cada línea una copia del nombre del platillo, el nombre de la variante, los nombres de las opciones con su costo extra, el precio unitario, la cantidad y el subtotal, de modo que cambios posteriores del menú no alteren el pedido.
- **RF-06**: El sistema deberá asignar al pedido el siguiente número de la sucursal para el día local de la sucursal (empezando en 1 cada día), sin repetir números aunque lleguen pedidos simultáneos.
- **RF-07**: Si llega otra petición con la misma clave de idempotencia para la misma sucursal, el sistema no deberá registrar otro pedido y deberá responder con el pedido ya registrado.

### HU-02: Consentimiento
Como restaurante quiero guardar la evidencia del consentimiento del cliente para cumplir la ley de protección de datos.

- **RF-08**: Si `consentimiento` falta o no es `true`, el sistema deberá responder 400 en `consentimiento` con "Debes aceptar el Aviso de Privacidad" y no registrar nada.
- **RF-09**: Cuando registra un pedido, el sistema deberá guardar en la misma transacción un registro de consentimiento con el teléfono, la fecha y hora, la versión vigente del aviso de privacidad del restaurante (014), la sucursal y el canal `Web`; si el restaurante no tiene un aviso válido, deberá responder 409 "Aviso de privacidad no disponible" y no registrar nada.

### HU-03: Cambios y cierre
Como cliente quiero saber si algo de mi pedido cambió o si la sucursal ya no atiende antes de que se registre.

- **RF-10**: Si alguna línea ya no es válida (variante no ofrecida, opciones que ya no están o que no cumplen las reglas de su grupo) o su precio unitario actual difiere del que vio el cliente, el sistema deberá responder 409 "El pedido cambió" sin registrar nada, con el detalle por línea (`quitada`, o `precio` con el precio anterior y el nuevo) y el total recalculado de las líneas válidas.
- **RF-11**: Si la sucursal está cerrada y cerró hace más de 30 minutos (o hoy no abrió), el sistema deberá responder 409 "Estamos cerrados, abrimos {día} a las {hora}" (o "Estamos cerrados por el momento" si no abre en los próximos 14 días) sin registrar nada; dentro de los 30 minutos posteriores al cierre deberá aceptar el pedido.
- **RF-12**: Si la sucursal no existe, está inactiva o es de otro restaurante, el sistema deberá responder 404 "Sucursal no disponible"; si el restaurante no existe o está inactivo, 404 "Restaurante no disponible".

### HU-04: Enviar desde "Tu pedido"
Como cliente quiero completar mis datos y enviar el pedido desde "Tu pedido" para no salir de la web.

- **RF-13**: Cuando hay líneas en "Tu pedido", el sistema deberá mostrar el formulario con "Nombre completo" y "Número de WhatsApp" (ambos obligatorios), la casilla de consentimiento desmarcada con el `textoConsentimiento` del aviso del restaurante, el enlace "Aviso de Privacidad" que abre `/r/{slug}/aviso-de-privacidad` en otra pestaña, y el botón "Enviar pedido".
- **RF-14**: El sistema deberá validar en el navegador el nombre y el teléfono con las reglas de RF-02 y mostrar el error junto a su campo sin enviar la petición; si se intenta enviar sin marcar la casilla, deberá mostrar "Debes aceptar el Aviso de Privacidad" junto a ella. Los errores 400 del servidor deberán mostrarse junto a su campo.
- **RF-15**: Cuando el servidor responde 409 "El pedido cambió", el sistema deberá mostrar "Tu pedido cambió" con la lista de cambios (platillo quitado, o precio anterior y nuevo), actualizar el pedido guardado en el navegador (quitar las líneas quitadas) y pedir enviar de nuevo; con los precios nuevos, el siguiente envío deberá aceptarse.
- **RF-16**: Cuando el pedido se registra, el sistema deberá vaciar el pedido guardado en el navegador para esa sucursal y mostrar "Pedido #{número} registrado", el total y el aviso "Muy pronto te enviaremos un código por WhatsApp para confirmarlo. Mientras tanto, si tienes prisa, escríbenos" con el WhatsApp de la sucursal; un doble clic o un reintento no deberá registrar dos pedidos (misma clave de idempotencia).
- **RF-17**: Si la sucursal está cerrada pero dentro de los 30 minutos posteriores al cierre, "Tu pedido" deberá mostrar "La sucursal acaba de cerrar; puedes terminar tu pedido" y permitir enviarlo; si el servidor responde 409 de cierre o de aviso no disponible, deberá mostrar ese mensaje y no vaciar el pedido.

## Requisitos no funcionales

- **RNF-01**: Aislamiento (Art. 12.5): los pedidos y consentimientos pertenecen a un restaurante y a una sucursal; un pedido nunca referencia variantes u opciones de otro restaurante (se responde como línea `quitada`).
- **RNF-02**: Dinero en `numeric(10,2)` y cálculo en `decimal` (nunca `float`); el total del navegador es sólo una vista previa.
- **RNF-03**: El registro (pedido, líneas, consentimiento y número) es atómico; con pedidos simultáneos en la misma sucursal y día no se repiten números (bloqueo de la fila de secuencia).
- **RNF-04**: Las reglas de validación y precio viven en el dominio, sin dependencias del canal web, para que el chatbot las reutilice.
- **RNF-05**: La pantalla funciona en 1440 y 390 px y sólo usa variables de tema (Art. 15.3).

## Fuera de alcance

- Envío y validación del código por WhatsApp, reenvíos, bloqueo, expiración a los 15 minutos y paso a `Confirmada` (WEB-03).
- Tablero de caja y cocina (WEB-05), impresión (E4), cancelación (WEB-06).
- Baja por "BAJA" y consentimiento del chatbot (US-01, US-03).
- Lada configurable por país (se fija México, +52).

## Preguntas abiertas

- Ninguna
