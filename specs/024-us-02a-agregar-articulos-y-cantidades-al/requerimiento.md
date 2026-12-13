---
feature: 024-us-02a-agregar-articulos-y-cantidades-al
estado: borrador
---
# Requerimiento: US-02a: Agregar artículos y cantidades al carrito por WhatsApp

## Contexto y propósito

Segundo paso del canal de pedidos por WhatsApp (épica E2). La feature 023 dejó al bot mostrando el menú de la
sucursal: categorías, platillos y el detalle de cada platillo. Esta feature permite **armar el pedido**: desde el
detalle de un platillo, el cliente lo agrega a su carrito eligiendo la variante (si tiene varias) y la cantidad; el
bot confirma cada agregado, muestra el carrito con su total y ofrece «Agregar más», «Ver carrito» y «Terminar pedido».

El cierre del pedido (nombre, número de orden, pedido en el tablero) es US-03, la feature siguiente. Mientras tanto,
«Terminar pedido» muestra el resumen del carrito con el aviso de que el cierre por WhatsApp llega pronto y conserva el
carrito. Los modificadores (p. ej. «elige 2 guisos») son US-02b: un platillo que exige elegir modificadores todavía no
se puede agregar por WhatsApp. Editar líneas del carrito es US-04.

Sigue sin haber cuenta de Meta: el bot responde en el buzón simulado de la 023 y la aceptación se hace con pruebas
automáticas que mandan mensajes firmados y leen el buzón.

## Actores

- **Cliente**: persona que escribe por WhatsApp al número de una sucursal. Se identifica por su teléfono; tiene a lo
  sumo un carrito por sucursal.
- **Sistema**: el bot de la 023, que atiende cada mensaje y guarda el carrito.

## Historias de usuario

### HU-01: Agregar un platillo al carrito
Como cliente quiero agregar un platillo a mi carrito eligiendo su tamaño y cuántos quiero para ir armando mi pedido.

- **RF-01**: Cuando el bot muestre el detalle de un platillo que se puede pedir por WhatsApp, el sistema deberá
  incluir el botón «Agregar» antes de «Ver platillos» y «Ver categorías».
- **RF-02**: Si el platillo exige elegir modificadores (algún grupo obligatorio que la web le pediría al cliente, del
  platillo o de todas sus variantes a la venta), el sistema deberá mostrar su detalle sin el botón «Agregar» y con el
  texto «Este platillo aún no se puede pedir por WhatsApp.» en lugar de «¿Qué quieres hacer?».
- **RF-03**: Cuando el cliente toque «Agregar» en un platillo con más de una variante que se pueda pedir, el sistema
  deberá responder «¿Qué tamaño quieres?» con una lista de esas variantes en el orden del menú, cada una con su nombre
  como título y su precio como descripción; las variantes que exigen modificadores no aparecen.
- **RF-04**: Cuando el cliente toque «Agregar» en un platillo con una sola variante que se pueda pedir, o elija una
  variante de la lista, el sistema deberá preguntar «¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.»
  con los botones «1», «2» y «3».
- **RF-05**: Mientras el bot espere la cantidad, cuando el cliente toque un botón de cantidad o escriba un número
  entero del 1 al 99 (con dígitos, o de «uno»/«una» a «diez» en palabras, sin importar mayúsculas ni acentos), el
  sistema deberá agregar esa cantidad de la variante al carrito.
- **RF-06**: Si, mientras el bot espera la cantidad, el cliente escribe algo que no es una cantidad válida (0, más de
  99, negativo, decimal u otro texto que no sea un comando) o envía otro tipo de mensaje, el sistema deberá responder
  «Escribe un número del 1 al 99.» con los botones «1», «2» y «3», y seguir esperando la cantidad.
- **RF-07**: Cuando se agregue una variante que ya está en el carrito sin modificadores, el sistema deberá sumar la
  cantidad a esa línea en lugar de crear otra; con configuración distinta (otra variante) deberá crear una línea nueva.
- **RF-08**: Si la suma de una línea pasaría de 99, el sistema no deberá cambiar el carrito y deberá responder «No
  puedes llevar más de 99 de un mismo platillo. Ya tienes {n} en tu carrito.» seguido de los botones del carrito
  (RF-10).
- **RF-09**: Si agregar una variante nueva haría que el carrito pase de 20 líneas (contando las que ya no están a la
  venta), el sistema no deberá cambiar el carrito y deberá responder «Tu carrito ya tiene 20 platillos distintos, que
  es el máximo. Escribe CANCELAR si quieres vaciarlo.» seguido de los botones del carrito (RF-10).
- **RF-10**: Cuando se agregue al carrito, el sistema deberá responder «{cantidad}x {platillo} agregado. Tu carrito:
  {artículos} artículos · {total}» con los botones «Agregar más» (lleva a la lista de categorías), «Ver carrito» y
  «Terminar pedido»; el nombre de la variante va entre paréntesis tras el platillo cuando el platillo tiene más de una
  variante activa en el catálogo (aunque alguna esté agotada); «artículos» es la suma de cantidades de las líneas a la venta y con 1 se escribe
  «1 artículo».
- **RF-11**: Si el cliente toca «Agregar», elige una variante o una cantidad de un platillo o variante que ya no está
  a la venta en la sucursal o que ya no se puede pedir por WhatsApp, el sistema deberá responder «Eso ya no está
  disponible.» seguido de la lista de categorías, sin cambiar el carrito.
- **RF-12**: Si la sucursal está fuera de horario, el sistema deberá responder a «Agregar», a la elección de variante
  o de cantidad (por botón o escrita), a «Ver carrito»/«CARRITO» y a «Terminar pedido»/«TERMINAR» con el mismo mensaje
  de cerrado de la 023, sin cambiar el carrito y dejando de esperar la cantidad; sólo «CANCELAR» y «BAJA» funcionan
  fuera de horario.

### HU-02: Ver el carrito y terminar el pedido
Como cliente quiero ver lo que llevo y su total, y marcar que terminé, para revisar mi pedido antes de cerrarlo.

- **RF-13**: Cuando el cliente toque «Ver carrito» o escriba «CARRITO» (aunque su conversación de 30 minutos haya
  terminado; lo mismo vale para «TERMINAR» en RF-15), el sistema deberá responder el resumen del
  carrito: «🛒 Tu carrito:», una línea por cada línea del carrito con el formato «{cantidad}x {platillo} · {subtotal}»
  (con la variante entre paréntesis como en RF-10) y al final «Total: {total}», seguido de los botones «Agregar más» y
  «Terminar pedido».
- **RF-14**: El resumen deberá calcular cada subtotal con el precio actual de la variante; una línea cuya variante ya
  no está a la venta en la sucursal se muestra como «{cantidad}x {platillo} · ya no disponible» y no suma al total.
- **RF-15**: Cuando el cliente toque «Terminar pedido» o escriba «TERMINAR» con el carrito no vacío, el sistema deberá
  responder el resumen del carrito seguido de «El cierre de pedidos por WhatsApp estará disponible muy pronto.» y los
  botones «Agregar más» y «Ver carrito», y conservar el carrito.
- **RF-16**: Si el carrito está vacío (o caducó), cuando el cliente pida verlo o terminar el pedido, el sistema deberá
  responder «Tu carrito está vacío.» seguido de la lista de categorías.

### HU-03: Vigencia y cancelación del carrito
Como cliente quiero que mi carrito me espere un rato y poder vaciarlo, para no perder lo que elegí ni quedarme con lo
que ya no quiero.

- **RF-17**: Cuando pasen 2 horas desde el último cambio del carrito (agregar), el sistema deberá darlo por caducado:
  a partir de ese momento se trata como vacío, y deberá borrarlo.
- **RF-18**: Cuando el bot envíe la bienvenida a un cliente con un carrito no vacío y vigente, el sistema deberá
  enviar después de la lista de categorías el mensaje «Tienes {artículos} artículos en tu carrito ({total}).» con los
  botones «Ver carrito» y «Terminar pedido».
- **RF-19**: Cuando el cliente escriba «CANCELAR» (sin importar mayúsculas, acentos ni signos), el sistema deberá
  vaciar su carrito, dejar de esperar una cantidad y responder «Listo, vacié tu carrito.» seguido de la lista de
  categorías; si el carrito ya estaba vacío, responde lo mismo.
- **RF-20**: Cuando el cliente escriba «BAJA», el sistema deberá además vaciar su carrito en esa sucursal, con la
  misma respuesta de la 023.
- **RF-21**: Cuando el bot responda el mensaje de ayuda, el sistema deberá listar los comandos: «No entendí tu
  mensaje. Escribe MENÚ para ver el menú, CARRITO para ver tu carrito, CANCELAR para vaciarlo o BAJA para dejar de
  recibir avisos.».

## Requisitos no funcionales

- **RNF-01**: El log nunca deberá contener el teléfono completo del cliente, el texto de sus mensajes ni el contenido
  del carrito (Constitución Art. 1.5).
- **RNF-02**: Los precios y la disponibilidad del carrito se leen del menú en cada respuesta, sin caché, de modo que un
  cambio en el backoffice se refleje en el siguiente resumen.
- **RNF-03**: Cada mensaje de un cliente se atiende en orden (regla de la 023), de modo que dos agregados seguidos del
  mismo cliente nunca pierden cantidades.

## Fuera de alcance

- Cerrar el pedido: total con IVA informativo, nombre, número de orden, pedido en el tablero, aviso de cambio de
  precio con reconfirmación y reactivar los avisos tras BAJA (US-03).
- Elegir modificadores y agregar platillos que los exigen (US-02b).
- Quitar líneas o cambiar cantidades del carrito (US-04).
- Pasar el carrito de WhatsApp a la web.
- Envío real por la Cloud API de Meta.

## Preguntas abiertas

- Ninguna
