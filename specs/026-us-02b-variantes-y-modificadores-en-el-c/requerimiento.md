---
feature: 026-us-02b-variantes-y-modificadores-en-el-c
estado: borrador
---
# Requerimiento: US-02b: variantes y modificadores en el chat de WhatsApp

## Contexto y propósito

Con la 023 el cliente consulta el menú por WhatsApp, con la 024 arma un carrito eligiendo tamaño y cantidad, y con la 025
cierra el pedido. Pero los platillos que exigen elegir modificadores (por ejemplo «Combinado → Elige 2 guisos») no se
pueden pedir: el bot muestra «Este platillo aún no se puede pedir por WhatsApp.» y esconde las variantes que los exigen;
además, los grupos opcionales («Extras») nunca se ofrecen. Esta feature implementa US-02b del backlog (E2): el bot
recorre los grupos de modificadores del platillo y de la variante elegida, valida mínimo y máximo, muestra el costo
extra de cada opción y agrega la línea con sus opciones, para que por WhatsApp se pueda pedir todo lo que se pide en la
web.

Las reglas son las de la web (013) y del pedido unificado (P-13, P-28): los grupos que aplican son los del platillo más
los de la variante (un grupo vinculado a ambos cuenta una vez), sólo grupos visibles (activos y completos, 011/RF-12) y
opciones activas, cada grupo con mínimo ≤ elegidas ≤ máximo, sin opciones repetidas, precio unitario = precio de la
variante + costos extra; dos líneas se combinan sólo si tienen la misma variante y las mismas opciones. La validación
final la hace `ValidadorPedido`, la misma de la web y del cierre por WhatsApp (025).

Decisiones del usuario:
- **Un toque por opción (A):** cada grupo se muestra como una lista de WhatsApp (una opción por fila, con su costo
  extra); tras cada toque el bot reenvía la lista sin las ya elegidas y con el avance; al llegar al máximo pasa solo al
  siguiente grupo y, cumplido el mínimo, aparece la fila «Listo».
- **Los grupos opcionales se preguntan siempre**, con una fila para saltarlos desde el primer momento.
- **«Volver a elegir»** en la lista de un grupo borra lo elegido en ese grupo y lo muestra de nuevo.
- **La elección a medias se guarda en la conversación de WhatsApp** (como hoy la cantidad en espera, 024): cualquier
  otra acción del cliente o el fin de su conversación de 30 minutos la descarta sin agregar nada.
- Las opciones se muestran debajo de cada línea, una por renglón («   + Tinga»), en el carrito, el resumen final y el
  ticket de WhatsApp.

## Actores

- **Cliente por WhatsApp:** escribe al número de la sucursal; elige platillo, tamaño, opciones y cantidad tocando filas
  y botones.
- **Bot de WhatsApp (sistema):** recorre los grupos, guarda la elección en curso en la conversación y agrega la línea.
- **Administrador del menú:** define grupos, opciones, mínimos, máximos y costos extra en el backoffice (009, 011); no
  cambia nada en esta feature.

## Historias de usuario

### HU-01: Elegir las opciones de un platillo
Como cliente por WhatsApp quiero elegir los guisos, salsas o extras de un platillo tocando opciones para poder pedir
cualquier platillo del menú sin salir del chat.

- **RF-01**: Cuando el bot muestre el detalle de un platillo con alguna variante a la venta, el sistema deberá incluir
  el botón «Agregar» aunque el platillo o sus variantes tengan grupos obligatorios; el texto «Este platillo aún no se
  puede pedir por WhatsApp.» deja de usarse (sustituye a 024/RF-02).
- **RF-02**: Cuando el cliente toque «Agregar» en un platillo con más de una variante a la venta, el sistema deberá
  listar en «¿Qué tamaño quieres?» todas esas variantes en el orden del menú, con su nombre como título y el precio de
  la variante como descripción, incluidas las que tienen grupos obligatorios (sustituye la exclusión de 024/RF-03).
- **RF-03**: Cuando el cliente elija la variante (o toque «Agregar» en un platillo con una sola variante a la venta) y
  a esa variante le apliquen grupos, el sistema deberá recorrerlos uno por uno antes de preguntar la cantidad, en el
  orden del panel de la web (013/RF-02): primero los del platillo y luego los de la variante, cada nivel por nombre, y
  un grupo vinculado a ambos sólo una vez; si no le aplica ningún grupo, deberá preguntar la cantidad como en 024/RF-04.
- **RF-04**: Por cada grupo, el sistema deberá enviar una lista de WhatsApp con el cuerpo «{grupo}: {regla}» (regla
  «Elige N» si mínimo y máximo son iguales, «Hasta N» si el mínimo es 0 y «Elige N a M» en otro caso, como 009/RF-19)
  y, si el cliente ya eligió alguna opción en ese grupo, una segunda línea «Llevas {k}: {opciones en el orden en que las
  eligió, separadas por ", "}»; el botón de la lista dice «Ver opciones» y hay una fila por cada opción del grupo aún no
  elegida, en el orden del menú (orden y nombre), con el nombre de la opción como título y «+{costo extra}» como
  descripción (sin descripción si el costo extra es 0).
- **RF-05**: Cuando el cliente toque una opción del grupo en curso, el sistema deberá añadirla a lo elegido; si con
  ella el grupo llega a su máximo, deberá pasar al siguiente grupo (o preguntar la cantidad si era el último); si no,
  deberá reenviar la lista del grupo (RF-04) con el avance.
- **RF-06**: Mientras lo elegido en el grupo en curso cumpla su mínimo y no llegue a su máximo, la lista deberá incluir
  la fila «✅ Listo» o, si no se ha elegido nada (grupo opcional), la fila «Ninguno»; cuando el cliente la toque, el
  sistema deberá pasar al siguiente grupo o preguntar la cantidad. Los grupos opcionales siempre se muestran.
- **RF-07**: Cuando, tras recorrer los grupos, el cliente dé la cantidad (botón o número escrito, 024/RF-05 y RF-06),
  el sistema deberá agregar al carrito la variante con las opciones elegidas en todos los grupos y la cantidad, y
  responder como en 024/RF-10.

### HU-02: Corregir y moverse durante la elección
Como cliente por WhatsApp quiero corregir un toque equivocado, ver todas las opciones aunque sean muchas y poder
salirme cuando quiera, para no tener que empezar de cero ni quedar atorado.

- **RF-08**: Si el cliente ya eligió al menos una opción en el grupo en curso, la lista deberá incluir la fila «↩️ Volver
  a elegir»; cuando la toque, el sistema deberá borrar las opciones elegidas en ese grupo (conservando las de los grupos
  anteriores) y reenviar la lista del grupo.
- **RF-09**: Si las opciones aún no elegidas y las filas «✅ Listo»/«Ninguno» y «↩️ Volver a elegir» que correspondan
  no caben en 10 filas, el sistema deberá repartir las opciones en páginas: cada página lleva las filas de control que
  correspondan, «Ver más ▸» si quedan opciones en páginas siguientes y, en las páginas después de la primera, «⬅ Volver
  al inicio» (a la primera página); al tocar «Ver más ▸» o «⬅ Volver al inicio» el sistema deberá enviar esa página sin
  cambiar lo elegido.
- **RF-10**: Si, mientras el cliente elige opciones, escribe un texto que no es un comando del bot o toca una fila que
  no corresponde al grupo en curso (una opción ya elegida, de otro grupo o de una lista anterior), el sistema deberá
  reenviar la primera página de la lista del grupo en curso sin cambiar lo elegido.
- **RF-11**: Cuando, mientras el cliente elige opciones o el bot espera la cantidad de una variante con opciones, el
  cliente haga cualquier otra acción del bot (otra categoría, otro platillo, «Agregar» u otra variante, «Ver carrito»,
  «Terminar pedido», MENÚ, CARRITO, TERMINAR, CANCELAR, BAJA o el saludo), el sistema deberá descartar la elección en
  curso sin agregar nada y responder a esa acción como hasta ahora.
- **RF-12**: Si el cliente toca una opción, «✅ Listo», «Ninguno», «↩️ Volver a elegir», una página de opciones o un
  botón de cantidad de una variante con grupos y no hay elección en curso para ese grupo o variante (su conversación de
  30 minutos terminó o la descartó otra acción), el sistema deberá responder «Esa elección ya terminó. Vuelve a tocar
  «Agregar» en el platillo.» seguido de la lista de categorías, sin cambiar el carrito.
- **RF-13**: Si, al tocar una opción o al dar la cantidad, la variante ya no está a la venta, el sistema deberá
  responder como en 024/RF-11 y descartar la elección; si la variante sigue a la venta pero alguna opción elegida o el
  grupo en curso ya no se ofrece o ya no aplica, deberá responder «Eso ya no está disponible.» y reiniciar la elección
  de esa variante desde su primer grupo.
- **RF-14**: Si la sucursal está fuera de horario, el sistema deberá responder a los toques de opción, «✅ Listo»,
  «Ninguno», «↩️ Volver a elegir», las páginas de opciones y la cantidad con el mensaje de cerrado de la 023 y descartar
  la elección en curso, igual que 024/RF-12.

### HU-03: Líneas con opciones en el carrito y el pedido
Como cliente por WhatsApp quiero ver lo que elegí y su precio en el carrito, en el resumen final y en mi ticket, para
confirmar que el pedido es el que quiero.

- **RF-15**: Cuando se agregue una variante con opciones, el sistema deberá sumar la cantidad a una línea existente
  sólo si tiene la misma variante y exactamente las mismas opciones (sin importar el orden en que se eligieron); si no,
  deberá crear una línea nueva; los topes de 99 por línea y 20 líneas de 024/RF-08 y RF-09 se aplican igual.
- **RF-16**: El sistema deberá calcular el precio unitario de una línea como el precio actual de su variante más los
  costos extra actuales de sus opciones, en el carrito (024/RF-10, RF-13, RF-14), en el resumen final y al registrar el
  pedido (025).
- **RF-17**: Cuando el bot muestre el resumen del carrito, el resumen final o el ticket de WhatsApp, el sistema deberá
  escribir debajo de cada línea con opciones un renglón «   + {opción}» por opción, en el orden de los grupos (RF-03) y,
  dentro de cada grupo, en el orden del menú.
- **RF-18**: Si una opción de una línea del carrito ya no se ofrece, o la combinación de opciones ya no cumple el
  mínimo o el máximo de algún grupo que aplica, el sistema deberá tratar la línea como «ya no disponible» en el resumen
  del carrito (024/RF-14) y como quitada al cerrar el pedido (025/RF-13).
- **RF-19**: Cuando el cliente confirme el pedido (025), el sistema deberá registrar cada línea con sus opciones, de
  modo que el tablero de Caja y Cocina (017) y el ticket impreso (022) las muestren como las de un pedido web; un cambio
  en el costo extra de una opción respecto de lo que mostró el resumen final cuenta como cambio de precio (025/RF-13).

## Requisitos no funcionales

- **RNF-01**: El sistema deberá decidir qué grupos aplican, su orden y si una combinación es válida con las mismas
  piezas que la web y el cierre (`GruposVisibles`, `ConstructorMenuOfrecido`/`MenuOfrecido`, `ValidadorPedido`); no
  deberá haber una segunda implementación de las reglas de mínimo y máximo.
- **RNF-02**: La elección en curso (variante, grupo en curso y opciones elegidas) deberá guardarse en la conversación de
  WhatsApp de la sucursal y caducar con ella (30 minutos); no deberá crear líneas en borrador en el carrito.
- **RNF-03**: Los carritos y botones de cantidad existentes sin opciones deberán seguir funcionando como en la 024; las
  líneas sin opciones no cambian de formato.
- **RNF-04**: El sistema no deberá registrar en los logs el teléfono, los textos del cliente ni las opciones elegidas
  (como 023/024/025).
- **RNF-05**: Cada mensaje del bot deberá respetar los límites de WhatsApp de la 023: lista de 10 filas como máximo,
  título de fila de 24 caracteres, descripción de 72, botón de lista de 20 y cuerpo de 1024 (recortando con
  `TextoWhatsApp`).

## Fuera de alcance

- Editar o quitar líneas del carrito y cambiar sus opciones después de agregarlas (US-04).
- Elegir la misma opción más de una vez en un grupo (la regla del pedido unificado no lo permite).
- Mostrar los grupos y opciones en el detalle del platillo antes de tocar «Agregar».
- Incluir las opciones en el texto de confirmación «{cantidad}x {platillo} agregado…» (024/RF-10 no cambia).
- Cambios en la web, el backoffice, el tablero o el ticket impreso (ya manejan opciones).
- Pasar el carrito de WhatsApp a la web.

## Preguntas abiertas

- Ninguna
