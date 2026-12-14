---
feature: 027-us-04-ver-y-editar-el-carrito-en-el-chat
estado: borrador
---
# Requerimiento: US-04: ver y editar el carrito en el chatbot

## Contexto y propósito

Con la 024 el cliente arma un carrito por WhatsApp y lo ve con «Ver carrito»/«CARRITO» (líneas, subtotales y total);
con la 025 lo cierra y con la 026 las líneas llevan sus opciones. Pero si se equivoca o cambia de idea, la única salida
es «CANCELAR», que vacía todo el carrito. Esta feature implementa US-04 del backlog (E2): desde el resumen del carrito,
o desde el resumen final antes de confirmar, el cliente elige una línea y la quita o le cambia la cantidad, y el bot le
muestra el carrito actualizado.

Las reglas son las del carrito de la 024: tope de 99 por línea (RN-C2), subtotales con el precio actual y líneas que ya
no están a la venta mostradas como «ya no disponible» sin sumar al total, vigencia de 2 horas desde el último cambio y
carrito vacío que no se puede terminar (RN-C1). Editar es un cambio del carrito: deja sin efecto el cierre en curso
(025/RF-12).

Decisiones del usuario:
- **Sólo quitar una línea y cambiar su cantidad.** Para cambiar el tamaño o las opciones el cliente quita la línea y la
  vuelve a agregar desde el menú.
- **«Editar carrito» también en el resumen final** (025/RF-05), como tercer botón tras «Confirmar pedido» y «Agregar
  más».
- **Enfoque A:** cada botón y fila de edición lleva el id de la línea sobre la que actúa; la cantidad nueva se escribe y
  la conversación guarda qué línea espera su cantidad (como hoy la variante en espera de la 024).

## Actores

- **Cliente por WhatsApp:** revisa su carrito y lo corrige tocando filas y botones y escribiendo la cantidad nueva.
- **Bot de WhatsApp (sistema):** muestra las líneas, aplica el cambio al carrito, guarda en la conversación la línea que
  espera cantidad y responde con el carrito actualizado.

## Historias de usuario

### HU-01: Elegir la línea del carrito que quiero cambiar
Como cliente por WhatsApp quiero abrir la edición del carrito y elegir uno de mis platillos para corregir mi pedido sin
tener que vaciarlo.

- **RF-01**: Cuando el bot muestre el resumen del carrito (024/RF-13), el sistema deberá acompañarlo de los botones
  «Agregar más», «Editar carrito» y «Terminar pedido», en ese orden (sustituye los dos botones de 024/RF-13); vale para
  todo lugar donde se muestra ese resumen, incluidos los de este documento.
- **RF-02**: Cuando el bot muestre el resumen final (025/RF-05), el sistema deberá acompañarlo de los botones
  «Confirmar pedido», «Agregar más» y «Editar carrito», en ese orden.
- **RF-03**: Cuando el cliente toque «Editar carrito» con el carrito no vacío, el sistema deberá enviar una lista de
  WhatsApp con el cuerpo «¿Qué platillo quieres cambiar?», el botón «Elegir platillo» y una fila por cada línea del
  carrito en su orden, con el título «{cantidad}x {platillo}» (con la variante entre paréntesis como en 024/RF-10) y
  la descripción «{subtotal}» (o «ya no disponible», 024/RF-14) seguida de « · » y las opciones de la línea separadas
  por «, » cuando las tiene; título y descripción se recortan a los límites de WhatsApp.
- **RF-04**: Si el carrito tiene más líneas de las que caben en una lista, el sistema deberá repartirlas en páginas con
  las filas «Ver más ▸» y «⬅ Volver al inicio», con las mismas reglas que las listas de la 023 (máximo 10 filas por
  lista); «⬅ Volver al inicio» lleva a la primera página de la misma lista.
- **RF-05**: Cuando el cliente toque una fila de la lista, el sistema deberá mostrar esa línea: «{cantidad}x
  {platillo} · {subtotal}» (o «· ya no disponible»), un renglón «   + {opción}» por cada opción y «¿Qué quieres
  hacer?», con los botones «Quitar», «Cambiar cantidad» y «Volver al carrito»; «Volver al carrito» responde el resumen
  del carrito (RF-01) sin cambiarlo.

### HU-02: Quitar una línea
Como cliente por WhatsApp quiero quitar un platillo de mi carrito para no pedir lo que ya no quiero.

- **RF-06**: Cuando el cliente toque «Quitar» en una línea, el sistema deberá quitarla del carrito y responder «Quitamos
  {platillo} de tu carrito.» (con la variante entre paréntesis como en 024/RF-10) seguido del resumen del carrito
  (RF-01) o, si quedó vacío, de «Tu carrito está vacío.» y la lista de categorías (024/RF-16), de modo que no se puede
  terminar un pedido vacío.

### HU-03: Cambiar la cantidad de una línea
Como cliente por WhatsApp quiero cambiar cuántos pido de un platillo para ajustar mi pedido sin quitarlo y volverlo a
agregar.

- **RF-07**: Cuando el cliente toque «Cambiar cantidad» en una línea, el sistema deberá responder «Llevas {cantidad}.
  ¿Cuántos quieres? Escribe un número del 0 al 99; con 0 lo quitas.» y esperar la cantidad de esa línea.
- **RF-08**: Mientras el bot espera la cantidad de una línea, cuando el cliente escriba un número entero del 1 al 99
  (con dígitos, o de «uno»/«una» a «diez» en palabras, como 024/RF-05), el sistema deberá dejar la línea con esa
  cantidad (sustituye la anterior, no la suma) y responder «Listo: {cantidad}x {platillo}.» seguido del resumen del
  carrito (RF-01); si es la misma cantidad que ya tenía, el carrito no cambia y la respuesta es la misma.
- **RF-09**: Mientras el bot espera la cantidad de una línea, cuando el cliente escriba 0 (o «cero»), el sistema deberá
  preguntar «¿Quitar {platillo} de tu carrito?» con los botones «Sí, quitar» y «No», y dejar de esperar la cantidad;
  «Sí, quitar» deberá quitar la línea como en RF-06 y «No» deberá responder el resumen del carrito (RF-01) sin cambiarlo.
- **RF-10**: Si, mientras el bot espera la cantidad de una línea, el cliente escribe algo que no es una cantidad válida
  (más de 99, negativo, decimal u otro texto que no sea un comando) o envía otro tipo de mensaje, el sistema deberá
  responder «Escribe un número del 0 al 99.» y seguir esperando la cantidad.
- **RF-11**: Mientras el bot espera la cantidad de una línea, cuando el cliente escriba un comando (MENÚ, CARRITO,
  TERMINAR, CANCELAR, BAJA) o un saludo, o toque cualquier botón o fila, el sistema deberá atenderlo como siempre y dejar de
  esperar la cantidad; el fin de la conversación de 30 minutos (023) también la descarta.

### HU-04: Ediciones seguras
Como cliente por WhatsApp quiero que mis cambios se apliquen sobre lo que de verdad tengo en el carrito para no
confirmar un pedido distinto al que veo.

- **RF-12**: Si el cliente toca una fila o un botón de edición («Quitar», «Cambiar cantidad», «Sí, quitar») de una
  línea que ya no está en el carrito, o escribe la cantidad de una línea que ya no está, el sistema no deberá cambiar el
  carrito y deberá responder «Esa línea ya no está en tu carrito.» seguido del resumen del carrito (RF-01) o, si está
  vacío, de «Tu carrito está vacío.» y la lista de categorías.
- **RF-13**: Si el cliente toca «Editar carrito» con el carrito vacío o caducado (024/RF-17), el sistema deberá
  responder «Tu carrito está vacío.» seguido de la lista de categorías.
- **RF-14**: Cuando el cliente quite una línea o le cambie la cantidad, el sistema deberá dejar el cierre sin efecto
  como en 025/RF-12 (al volver a «Terminar pedido» pide de nuevo el nombre, con «Usar {nombre}», y un resumen final
  anterior ya no está vigente, 025/RF-11) y contar el cambio para la vigencia del carrito de 2 horas (024/RF-17); ver
  la lista o una línea, o volver al carrito, no cambia el carrito ni el cierre.
- **RF-15**: Si la sucursal está fuera de horario, el sistema deberá responder a «Editar carrito», a las filas de la
  lista de líneas, a «Quitar», «Cambiar cantidad», «Sí, quitar» y a la cantidad escrita con el mismo mensaje de cerrado
  de la 023, sin cambiar el carrito y dejando de esperar la cantidad (extiende 024/RF-12).
- **RF-16**: Una línea cuya variante ya no está a la venta deberá poder verse, quitarse y cambiar de cantidad como
  cualquier otra; sigue mostrándose como «ya no disponible» y sin sumar al total (024/RF-14).
- **RF-17**: Si el mismo mensaje de WhatsApp llega más de una vez (reintento del proveedor), el sistema deberá aplicar
  la edición una sola vez.

## Requisitos no funcionales

- **RNF-01**: El sistema no deberá escribir en los logs el teléfono, el texto del cliente ni el contenido del carrito
  (constitución Art. 1.5); sólo ids y resultados.
- **RNF-02**: Los mensajes deberán respetar los límites de WhatsApp: máximo 3 botones de hasta 20 caracteres, listas de
  máximo 10 filas con título de hasta 24 y descripción de hasta 72 caracteres, e ids de hasta 200 caracteres.
- **RNF-03**: Los subtotales y el total que se muestran tras cada edición deberán calcularse con los precios actuales
  del menú de la sucursal, como el resumen de la 024.
- **RNF-04**: La línea que espera su cantidad deberá guardarse sólo en la conversación de WhatsApp, junto a la variante
  en espera de la 024, y borrarse en cuanto el cliente haga otra acción.

## Fuera de alcance

- Cambiar el tamaño (variante) o las opciones de una línea: se quita y se vuelve a agregar.
- Botones de cantidad para la cantidad nueva: se escribe.
- Deshacer una edición, y un comando de texto para editar (p. ej. «EDITAR»).
- Agregar «Editar carrito» al mensaje de «agregado» (024/RF-10), que ya tiene tres botones.
- Editar un pedido ya confirmado.
- Las historias de impresión pendientes del backlog (PRN-03a, PRN-03b, PRN-04).

## Preguntas abiertas

- Ninguna
