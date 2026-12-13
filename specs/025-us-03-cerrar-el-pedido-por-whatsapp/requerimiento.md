---
feature: 025-us-03-cerrar-el-pedido-por-whatsapp
estado: borrador
---
# Requerimiento: US-03: cerrar el pedido por WhatsApp

## Contexto y propósito

Con la 023 el cliente consulta el menú por WhatsApp y con la 024 arma un carrito, pero «Terminar pedido» sólo muestra el
resumen con el aviso «El cierre de pedidos por WhatsApp estará disponible muy pronto.». Esta feature implementa US-03
del backlog (E2): el bot pide el nombre del cliente, le muestra el resumen final con el total, y al tocar «Confirmar
pedido» registra el pedido y le entrega su número, para que un cliente pueda pedir de principio a fin sin salir de
WhatsApp.

El pedido es el mismo modelo que el de la web (Modelo de pedido unificado, P-13): misma validación y precio
(`ValidadorPedido`), misma numeración diaria por sucursal, mismo registro de consentimiento con la versión del aviso de
privacidad, mismo margen de 30 minutos tras el cierre (015/RF-11), mismo tablero (017) e impresión (021/022). A
diferencia de la web no hace falta un código de verificación (016): el cliente ya escribe desde su número, así que el
pedido se registra directamente en estado `Confirmada` con canal `WhatsAppBot`; con eso aparece en Caja y Cocina, se
imprime y recibe el aviso de «orden lista» de la 020.

Decisiones del usuario:
- **Confirmación final explícita (A):** tras el nombre, el bot muestra el resumen final (líneas, total, IVA incluido,
  pago al recoger, nombre y aviso de privacidad) con los botones «Confirmar pedido» y «Agregar más»; sólo el botón
  registra el pedido y equivale a aceptar el aviso de privacidad.
- **El bot recuerda el nombre:** si el teléfono ya tiene pedidos en el restaurante, ofrece un botón para usar el último
  nombre, además de dejar escribir otro.
- **Arquitectura (A):** un cierre propio del bot que reutiliza las piezas del pedido web; lo que hoy hace la
  confirmación web después de confirmar (trabajos de impresión y aviso al tablero) pasa a una pieza compartida.
- Flujo aprobado: nombre con las reglas de la web; MENÚ, CARRITO, CANCELAR y BAJA siguen funcionando mientras se espera
  el nombre; si algo cambió al confirmar se muestran los cambios y se pide confirmar de nuevo (P-31); el pedido sólo
  existe al confirmar; un doble toque no crea dos pedidos.
- Máximo 3 pedidos confirmados por WhatsApp por teléfono y sucursal en una hora.

## Actores

- **Cliente**: persona que escribe al WhatsApp del restaurante desde su teléfono, con un carrito armado (024).
- **Personal de Caja y Cocina**: recibe el pedido en su tablero (017) y en la impresora (021/022), sin cambios en sus
  pantallas.

## Historias de usuario

### HU-01: Identificarme con mi nombre
Como cliente quiero dar mi nombre al terminar el pedido para que me lo entreguen al recogerlo.

- **RF-01**: Cuando el cliente toca «Terminar pedido» o escribe TERMINAR con un carrito vigente que tiene alguna línea a la venta, el sistema deberá quitar del carrito las líneas que ya no están a la venta y responder «Para identificar tu pedido al recogerlo, por favor escribe tu nombre.», precedido de «Quitamos de tu carrito lo que ya no está disponible: {platillos}.» si quitó alguna.
- **RF-02**: Si el teléfono tiene algún pedido confirmado en el restaurante (confirmado, en preparación, listo o entregado, de cualquier canal), o el cliente ya escribió un nombre válido para este carrito, el sistema deberá acompañar la petición del nombre con el botón «Usar {nombre}» (el escrito en este carrito o, si no hay, el de su pedido confirmado más reciente en el restaurante, con el título del botón recortado al límite de 20 caracteres de WhatsApp); al tocarlo deberá usar ese nombre completo.
- **RF-03**: Mientras espera el nombre, cuando el cliente escribe un texto que no es un comando (MENÚ, CARRITO, TERMINAR, CANCELAR, BAJA) ni un saludo, el sistema deberá tomarlo como el nombre: si cumple las reglas del nombre de la web (015/RF-02: de 3 a 80 caracteres tras recortar, sólo letras con acentos y ñ, espacios, apóstrofo y guion), deberá guardarlo recortado y mostrar el resumen final (RF-05); si no, deberá responder «Escribe tu nombre con letras, de 3 a 80 caracteres.» y seguir esperando.
- **RF-04**: Mientras espera el nombre, cuando el cliente escribe un comando o toca un botón o una fila, el sistema deberá atenderlo como en la 024 y dejar de esperar el nombre; un saludo deberá repetir la petición del nombre.

### HU-02: Revisar y confirmar mi pedido
Como cliente quiero ver el total exacto antes de confirmar y recibir mi número de orden para recoger mi pedido.

- **RF-05**: Cuando el cliente da un nombre válido, el sistema deberá mostrar el resumen final: «🧾 Tu pedido en {sucursal}:», una línea por línea «{cantidad}x {platillo} · {subtotal}», «Total: {total}», «IVA incluido: {iva}», «Pago al recoger en caja.», «A nombre de: {nombre}» y «Al confirmar aceptas nuestro Aviso de Privacidad: {enlace}», con los botones «Confirmar pedido» y «Agregar más».
- **RF-06**: El sistema deberá calcular el total del resumen final y del pedido en el servidor con los precios actuales (precio de la variante × cantidad) y el IVA incluido con la tasa del ticket (16 %), redondeado a centavos.
- **RF-07**: Cuando el cliente toca «Confirmar pedido» del resumen vigente y nada cambió, el sistema deberá registrar en una sola transacción el pedido con el siguiente número diario de la sucursal, estado `Confirmada`, canal `WhatsAppBot`, el nombre, el teléfono y la copia de nombre y precio de cada línea; el consentimiento con la versión vigente del aviso de privacidad y canal `WhatsAppBot`; los trabajos de impresión de la sucursal; quitar la baja de avisos del teléfono en esa sucursal si la tenía (como 023/RF-23); y borrar el carrito.
- **RF-08**: Cuando el pedido queda registrado, el sistema deberá responder el ticket digital: «✅ Pedido #{número} confirmado», «A nombre de: {nombre}», las líneas, «Total: {total}», «IVA incluido: {iva}», «Pago al recoger en caja.» y «Te avisaremos por aquí cuando esté listo para recoger.».
- **RF-09**: Cuando el pedido queda registrado, el sistema deberá avisar a los tableros de Caja y Cocina y a los teléfonos de impresión de la sucursal igual que al confirmar un pedido web (017/RF-18, 021/RF-19); un fallo de esos avisos no deberá deshacer el pedido ni cambiar la respuesta al cliente.
- **RF-10**: Si llega de nuevo «Confirmar pedido» de un resumen cuyo pedido ya se registró (doble toque o reintento), el sistema no deberá registrar otro pedido y deberá responder otra vez el ticket de RF-08 de ese pedido.
- **RF-11**: Si el cliente toca «Confirmar pedido» de un resumen que ya no es el vigente (el carrito cambió, se vació o caducó) y no hay pedido registrado con él, el sistema deberá responder «Ese resumen ya no está vigente.» seguido del resumen del carrito de la 024 (o «Tu carrito está vacío.» y las categorías).
- **RF-12**: Cuando el cliente toca «Agregar más» en el resumen final, o agrega o vacía algo del carrito, el sistema deberá dejar el cierre sin efecto; al volver a «Terminar pedido» deberá pedir de nuevo el nombre (RF-01, RF-02).

### HU-03: Cambios, horario y límites al cerrar
Como cliente quiero saber si algo cambió o si ya no puedo pedir antes de que se registre mi pedido.

- **RF-13**: Si al confirmar alguna línea ya no está a la venta o su precio difiere del que mostró el resumen final, el sistema no deberá registrar el pedido, deberá quitar del carrito las líneas que ya no están a la venta y responder «Tu pedido cambió:» con una línea por cambio («{platillo}: ya no está disponible, lo quitamos.» o «{platillo}: ahora {precio nuevo} (antes {precio anterior}).») seguido de un nuevo resumen final con sus botones; si no queda ninguna línea, deberá responder «Tu pedido cambió:», los cambios, «Tu carrito quedó vacío.» y las categorías.
- **RF-14**: Si la sucursal está cerrada y cerró hace más de 30 minutos (o hoy no abrió), cuando el cliente toca «Terminar pedido», da su nombre o toca «Confirmar pedido», el sistema deberá responder el mensaje de cerrado de la 023 sin registrar nada y conservar el carrito; dentro de los 30 minutos posteriores al cierre deberá permitir cerrar el pedido.
- **RF-15**: Si el restaurante no tiene un aviso de privacidad válido, cuando el cliente toca «Terminar pedido» o «Confirmar pedido», el sistema deberá responder «Por ahora no podemos recibir pedidos por WhatsApp. Escríbenos más tarde.» sin registrar nada y conservar el carrito.
- **RF-16**: Si el teléfono ya tiene 3 pedidos de canal `WhatsAppBot` creados en la sucursal en la última hora, cuando toca «Confirmar pedido», el sistema deberá responder «Ya hiciste varios pedidos en la última hora. Si necesitas algo más, llama a la sucursal.» sin registrar nada y conservar el carrito.
- **RF-17**: Si la sucursal o el restaurante están inactivos, el sistema deberá responder el texto de inactiva de la 023 y no registrar nada.

### HU-04: Mi pedido llega al restaurante
Como personal de Caja y Cocina quiero recibir los pedidos de WhatsApp igual que los de la web para prepararlos y cobrarlos.

- **RF-18**: Cuando se registra un pedido por WhatsApp, el sistema deberá mostrarlo en los tableros de Caja y Cocina con la etiqueta de canal «WhatsApp» y crear sus tickets de Cocina y Mostrador, con las mismas reglas que un pedido web confirmado.
- **RF-19**: El sistema deberá numerar los pedidos de WhatsApp con la misma secuencia diaria por sucursal que los pedidos web, sin repetir números aunque se confirmen pedidos simultáneos de ambos canales.
- **RF-20**: Cuando un pedido de WhatsApp pasa a «lista para entrega», el sistema deberá avisar al cliente por WhatsApp como a un pedido web (020).

## Requisitos no funcionales

- **RNF-01**: Los registros nunca contienen el teléfono, el nombre, el texto de los mensajes ni el contenido del pedido; sólo ids (Art. 1.5).
- **RNF-02**: Paridad de reglas (P-13): un mismo carrito es válido o inválido igual que un pedido web; la validación y el precio usan `ValidadorPedido` y el menú ofrecido de la web, nunca una copia.
- **RNF-03**: El registro (número, pedido, líneas, consentimiento, trabajos de impresión, baja y borrado del carrito) es atómico; un fallo antes de terminar no deja pedido ni consume carrito.
- **RNF-04**: Dinero en `numeric(10,2)` y cálculo en `decimal`.
- **RNF-05**: Los mensajes de la bandeja se siguen atendiendo en orden por teléfono (023); un reintento del procesamiento no crea dos pedidos.

## Fuera de alcance

- Modificadores por WhatsApp (US-02b): los platillos que los exigen siguen sin poder agregarse.
- Editar líneas del carrito (US-04).
- Que el cliente cancele por WhatsApp un pedido ya confirmado; lo cancela Caja (018).
- Prefijo de sucursal en el número de orden (P-21): se usa «#{número}» como en la web.
- Cambios en las pantallas de Caja, Cocina o la web.
- Envío real por Meta (sigue el buzón y el modo de pruebas de la 023).

## Preguntas abiertas

- Ninguna
