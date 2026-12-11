---
feature: 019-ocultar-telefono-y-texto-en-el-log-del-e
estado: borrador
---
# Requerimiento: Ocultar teléfono y texto en el log del enviador de WhatsApp (Art. 1.5)

## Contexto y propósito

Mientras no exista el envío real por la Cloud API de WhatsApp (HT-WA), todos los mensajes al cliente pasan por
`EnviadorWhatsAppRegistro`, un enviador provisional. No envía nada: escribe una línea en el log con el número de la
sucursal, **el teléfono del cliente y el texto completo del mensaje**, y responde que se envió. Lo usan tres mensajes:

- el código de confirmación del pedido web (016);
- el reenvío de ese código (016);
- el aviso de cancelación (018), que puede incluir el texto libre del motivo «Otro» que escribe Caja.

Eso incumple el Art. 1.5 de la constitución («Datos sensibles **no se registran** en logs»): el teléfono es un dato
personal, el código de confirmación es una credencial de un solo uso y el motivo libre puede contener cualquier
cosa. Esta feature deja el log sin esos datos.

Decisión del usuario (recomendación aceptada):
- **Se oculta todo, sin excepción para el código.** El log no conserva el texto del mensaje, tampoco el código de
  confirmación. Consecuencia aceptada: con `WHATSAPP_MODO_PRUEBAS` apagado, el código no se puede leer en ningún
  sitio hasta que llegue el WhatsApp real. Hoy nadie lee esos logs para atender pedidos. Para probar y aceptar se
  sigue usando el modo de pruebas, que muestra el código en pantalla (016/RF-04), sin cambios.

Propuestas sin objeción (el usuario puede corregirlas al revisar):
- El teléfono aparece enmascarado: sólo sus 4 últimos dígitos, precedidos de `•••` (p. ej. `•••4567`). Basta para
  distinguir a un cliente al diagnosticar, sin revelar el número.
- Del texto sólo queda su longitud en caracteres, para comprobar que se generó un mensaje sin mostrar su contenido.
- El número de la sucursal se sigue registrando: es el número público del negocio, no un dato del cliente.

Historias del backlog que implementa (Art. 14): ninguna nueva; corrige un incumplimiento del Art. 1.5 que quedó
anotado como pendiente al cerrar 016 y 018.

## Actores

- **Operador del sistema**: quien lee los logs del servidor para diagnosticar.
- **Cliente**: la persona cuyo teléfono y mensajes deben quedar fuera de los logs.

## Historias de usuario

### HU-01: Log del enviador provisional sin datos del cliente
Como operador del sistema quiero que el log del enviador provisional de WhatsApp no contenga el teléfono ni el texto
del mensaje para cumplir el Art. 1.5 sin perder la traza de que hubo un envío.

- **RF-01**: Cuando el enviador provisional registre un envío, el sistema deberá escribir una única línea de log de
  nivel `Information` con el número de la sucursal, el teléfono enmascarado y la longitud del texto en caracteres.
- **RF-02**: Cuando el enviador provisional registre un envío, el sistema deberá omitir del log el teléfono completo
  del cliente y cualquier parte del texto del mensaje, incluido el código de confirmación y el motivo de cancelación.
- **RF-03**: Cuando el teléfono tenga más de 4 dígitos, el sistema deberá enmascararlo como `•••` seguido de sus 4
  últimos dígitos, ignorando cualquier carácter que no sea dígito (`+`, espacios, guiones).
- **RF-04**: Si el teléfono tiene 4 dígitos o menos, o está vacío, el sistema deberá enmascararlo como `•••` sin
  ningún dígito.
- **RF-05**: Cuando el enviador provisional registre un envío, el sistema deberá seguir devolviendo `true`, de modo
  que el código, el reenvío y el aviso de cancelación se comporten igual que antes.

## Requisitos no funcionales

- **RNF-01**: El enmascarado no deberá revelar la longitud del teléfono: el prefijo es siempre `•••`, sin importar
  cuántos dígitos se ocultan.
- **RNF-02**: La interfaz `IEnviadorWhatsApp` y sus llamadores no cambian; el cambio queda dentro del enviador
  provisional, de modo que el enviador real (HT-WA) no hereda ninguna regla de log de esta feature.
- **RNF-03**: La documentación que hoy describe el log «con sucursal, teléfono y texto» (glosarios y mapa de
  arquitectura) deberá describir el nuevo contenido (Art. 5).

## Fuera de alcance

- El envío real por la Cloud API de WhatsApp (HT-WA).
- Un límite de tiempo propio para el envío (pendiente anotado en 018).
- Cambiar el modo de pruebas (`WHATSAPP_MODO_PRUEBAS`) o la forma en que muestra el código en pantalla.
- Revisar otros logs del sistema: los registros de error de los llamadores ya llevan sólo el id del pedido, la
  sucursal y el tipo de envío (016, 018).

## Preguntas abiertas

- Ninguna
