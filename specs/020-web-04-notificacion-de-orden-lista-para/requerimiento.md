---
feature: 020-web-04-notificacion-de-orden-lista-para
estado: borrador
---
# Requerimiento: WEB-04: Notificación de Orden Lista para Entrega

## Contexto y propósito

Con la 017, Cocina marca "Lista" un pedido `EnPreparacion`: pasa a `ListaParaEntrega`, sale de la vista Cocina y en
Caja aparece como "Lista para entregar". Pero el cliente no se entera: tiene que adivinar cuándo pasar. La 017 dejó
fuera, a propósito, el aviso por WhatsApp que pide WEB-04.

Esta feature completa WEB-04: cuando un pedido pasa a `ListaParaEntrega`, el cliente recibe por WhatsApp
"¡Hola [Nombre]! Tu orden #[N] está lista. Ya puedes pasar a recogerla." desde el número de la sucursal. Si el
aviso no sale, el pedido queda marcado y Caja ve en su tarjeta que hay que vocear al cliente.

Decisiones del usuario (propuesta aceptada):
- **Dónde se ve el fallo:** en la tarjeta del pedido en Caja, con la etiqueta
  "⚠ No se pudo avisar por WhatsApp — vocear al cliente". Queda guardada en el pedido (se ve también al recargar o
  en otra caja) y se mantiene hasta que el pedido se entrega. Cocina no ve nada: quien pulsa "Lista" es Cocina, pero
  quien atiende al cliente que llega es Caja.
- **La baja de avisos (P-43) queda fuera:** el comando "BAJA" nace con el chatbot (US-01) y hoy no hay ningún dato
  de baja. US-01 conectará la baja con este aviso.

Propuestas sin objeción (el usuario puede corregirlas al revisar):
- El aviso se envía después de guardar el cambio a `ListaParaEntrega` y sólo si el pedido cambió de verdad; repetir
  "Lista" sobre un pedido que ya está listo no reenvía el mensaje (igual que la cancelación de 018).
- Un envío fallido no deshace "Lista" y no cambia la respuesta a Cocina.
- No hay reintento automático del envío (el backlog lo marca como opcional).
- Mientras no exista HT-WA, el aviso pasa por el enviador provisional de 019, que siempre lo da por enviado; la
  etiqueta sólo aparecerá cuando llegue el envío real o si el enviador lanza un error.

Historias del backlog que implementa (Art. 14): **WEB-04** (CA1–CA4 y la regla de falla de envío; la parte de la
baja activa de P-43 queda para US-01; la "plantilla de utilidad aprobada por Meta" es parte de HT-WA).

## Actores

- **Cocinero** (`cocinero`) y **administradores** (`administrador_general`, `administrador_sucursal`): marcan
  "Lista" desde la vista Cocina (017).
- **Cajero** (`cajero`) y **administradores**: ven en Caja la etiqueta de aviso fallido y vocean al cliente.
- **Cliente**: recibe el WhatsApp de orden lista.

## Historias de usuario

### HU-01: Aviso al cliente cuando su orden está lista
Como cliente quiero recibir un WhatsApp cuando mi orden esté lista para saber que ya puedo pasar a recogerla.

- **RF-01**: Cuando un pedido pase de `EnPreparacion` a `ListaParaEntrega` con `POST …/tablero/pedidos/{id}/lista`,
  el sistema deberá enviar al teléfono del cliente, desde el número de WhatsApp de la sucursal del pedido, el texto
  exacto `¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a recogerla.`, con el nombre del cliente
  tal como se guardó en el pedido y el número del pedido.
- **RF-02**: El sistema deberá enviar el aviso sólo después de guardar el cambio a `ListaParaEntrega` y de avisar a
  los tableros; si la petición no cambió el pedido (ya estaba en `ListaParaEntrega`), no deberá enviar nada.
- **RF-03**: Si la transición no se permite (p. ej. "Lista" sobre un pedido `Confirmada` o `PendienteConfirmacion`),
  el sistema deberá responder 400 como en 017 y no deberá enviar ningún mensaje.
- **RF-04**: Cuando el aviso se envíe, la respuesta a Cocina deberá ser la misma de 017 (200 con id, estado, pagado
  y fecha de pago).

### HU-02: Caja sabe cuándo vocear al cliente
Como cajero quiero ver en la tarjeta del pedido que el aviso por WhatsApp no salió para vocear al cliente cuando
llegue.

- **RF-05**: Si el enviador devuelve `false` o lanza una excepción, o no se encuentra la sucursal del pedido, el
  sistema deberá mantener el pedido en `ListaParaEntrega`, marcarlo con aviso de lista fallido, guardarlo y avisar
  a los tableros de la sucursal que el pedido cambió; la respuesta a Cocina deberá seguir siendo 200.
- **RF-06**: Cuando un usuario autorizado consulte `GET …/tablero/caja`, el sistema deberá incluir en cada pedido
  el campo `avisoListaFallido` (booleano, `false` salvo que el aviso de lista haya fallado).
- **RF-07**: Mientras un pedido esté en `ListaParaEntrega` con `avisoListaFallido` verdadero, la tarjeta de Caja
  deberá mostrar la etiqueta `⚠ No se pudo avisar por WhatsApp — vocear al cliente`; con `avisoListaFallido` falso
  no deberá mostrarla.
- **RF-08**: Cuando el pedido se marque con aviso fallido, las vistas de Caja abiertas de esa sucursal deberán
  mostrar la etiqueta sin recargar la página, mediante el aviso en tiempo real existente (017).
- **RF-09**: Si un envío falla, el sistema deberá registrar en el log sólo el id del pedido, sin nombre, teléfono
  ni texto del mensaje (Art. 1.5).

## Requisitos no funcionales

- **RNF-01**: El envío del WhatsApp y el guardado de la marca de fallo no deberán usar el token de la petición: el
  pedido ya quedó listo y el cliente debe enterarse aunque Cocina cierre la página.
- **RNF-02**: Si al guardar la marca de fallo hay un conflicto de concurrencia (p. ej. Caja marcó "Pagado" al mismo
  tiempo), el sistema deberá recargar el pedido y volver a marcarlo una vez; si vuelve a fallar, deberá registrar
  sólo el id del pedido y no cambiar la respuesta a Cocina.
- **RNF-03**: La etiqueta de Caja deberá usar sólo variables de tema y verse en los proyectos `escritorio` (1440)
  y `movil` (390).
- **RNF-04**: La documentación del API (`docs/context/http/tablero.http`), los glosarios y el mapa de arquitectura
  deberán describir el aviso de lista y el campo `avisoListaFallido` (Art. 5).

## Fuera de alcance

- La baja de avisos por WhatsApp (P-43) y su etiqueta "Cliente sin avisos por WhatsApp — vocear": llegan con US-01.
- El envío real por la Cloud API y la plantilla de utilidad aprobada por Meta (HT-WA).
- Reintentos automáticos del envío y un límite de tiempo propio para el enviador.
- Quitar la etiqueta a mano desde Caja; desaparece al entregar el pedido.
- Mostrar el fallo en la vista Cocina.

## Preguntas abiertas

- Ninguna
