---
feature: 022-prn-01-generacion-del-formato-de-ticket
estado: borrador
---
# Requerimiento: PRN-01: Generación del formato de ticket

## Contexto y propósito

La feature 021 (HT-PRN) creó la cola de impresión: al confirmarse un pedido se crea un trabajo por estación
(Mostrador, Cocina) que atienda algún teléfono activo de la sucursal, y el teléfono consulta la cola, **reclama** un
trabajo e informa si lo imprimió. Pero el trabajo sólo identifica pedido y estación: todavía no hay nada que
imprimir.

Esta feature genera el **contenido del ticket**: el texto ya maquetado al ancho de la impresora térmica (32
caracteres en 58 mm, 48 en 80 mm) y codificado en comandos ESC/POS, listo para que el teléfono lo mande tal cual por
Bluetooth (P-47). Es legible y útil en cada estación: la cocina ve qué preparar sin precios que estorben y el
mostrador ve la cuenta completa para cobrar al recoger (P-09). Además, un pedido cancelado que todavía no se imprimió
ya no se imprime.

La app Android (PRN-03a) todavía no existe: aquí el teléfono se simula llamando a la API, como en 021.

Decisiones del usuario:
- **Contenido por estación:** el ticket de **Cocina** no lleva ningún precio; el de **Mostrador** lleva todo: precios
  por línea, total, la leyenda de IVA y "Pago al recoger en caja".
- **IVA:** todas las sucursales usan **16 %** (ninguna en zona fronteriza): tasa fija, sin configuración. Los precios
  incluyen IVA (P-08), así que la leyenda informa `IVA incluido: $X` con X = total × 16 / 116.
- **Pedidos cancelados:** si el ticket todavía no se imprimió, ya no se imprime. Si ya se imprimió, esta feature no
  imprime nada más (el personal ve la cancelación en el tablero; un ticket "CANCELADO" queda para después).
- **Cuándo se arma (opción A):** el ticket se arma **cuando un teléfono reclama el trabajo**, con el ancho de esa
  impresora. Un trabajo es por estación y la pueden atender teléfonos de 58 y 80 mm, así que el ancho sólo se conoce
  al reclamar. Se aparta de la letra del backlog ("generar al guardar", RN1.2) pero cumple su intención: el ticket
  sale al instante y la cola sigue siendo asíncrona. No se guarda el ticket: los datos del pedido no cambian tras
  confirmarse, así que armarlo de nuevo da el mismo resultado.

Propuestas sin objeción (el usuario puede corregirlas al revisar):
- La fecha y hora impresas son las de **creación del pedido**, en la zona horaria de la sucursal.
- Montos con formato `$1,234.50`. Los modificadores no llevan precio propio: el subtotal de la línea ya los incluye.
- La variante `Regular` (la que se pone por defecto) no se imprime.
- Como los platillos no tienen estación, el ticket de Cocina lleva todos los platillos del pedido.

## Actores

- **Teléfono de impresión** (dispositivo de 021): reclama trabajos y recibe el ticket para imprimirlo.
- **Cocinero:** lee el ticket de Cocina para preparar el pedido.
- **Cajero:** lee el ticket de Mostrador para entregar y cobrar.
- **Cajero (cancelación, 018):** al cancelar en caja un pedido confirmado, sus tickets aún no impresos dejan de
  imprimirse. (El cliente sólo puede cancelar antes de confirmar, cuando todavía no hay trabajos de impresión.)

## Historias de usuario

### HU-01: El teléfono recibe el ticket listo para imprimir
Como teléfono de impresión quiero recibir el ticket ya maquetado en ESC/POS al reclamar un trabajo para mandarlo
tal cual a la impresora Bluetooth.

- **RF-01**: Cuando un dispositivo reclama un trabajo con éxito, el sistema deberá responder, además de los datos del
  trabajo, el campo `ticket` con los bytes ESC/POS del ticket codificados en base64.
- **RF-02**: Cuando el sistema arma un ticket, deberá usar el ancho de la impresora del dispositivo que reclama: 32
  caracteres por renglón si es de 58 mm y 48 si es de 80 mm; ningún renglón deberá exceder ese ancho.
- **RF-03**: Cuando el sistema arma un ticket, deberá empezar reiniciando la impresora (`ESC @`) y seleccionando la
  página de códigos CP858 (`ESC t 19`), codificar el texto en CP858 y terminar avanzando el papel y cortándolo
  (`GS V 66 3`).
- **RF-04**: Si un texto del ticket contiene un carácter que no existe en CP858, el sistema deberá imprimir `?` en su
  lugar; la Ñ, las vocales acentuadas, la ü, `¿` y `¡` deberán imprimirse tal cual.

### HU-02: Ticket de Cocina
Como cocinero quiero un ticket con el pedido y sus modificadores, sin precios, para preparar lo que se pidió sin
distracciones.

- **RF-05**: Cuando el sistema arma un ticket, deberá encabezarlo, en este orden, con: el nombre de la sucursal
  centrado; la estación centrada (`COCINA` o `MOSTRADOR`); `ORDEN #<número>` centrado en doble alto y doble ancho;
  el canal (`Web` o `WhatsApp`) seguido de ` · ` y la fecha y hora de creación del pedido en la zona horaria de la
  sucursal con formato `dd/MM/yyyy HH:mm`; y `Cliente: <nombre>`; seguido de un renglón separador de guiones.
- **RF-06**: Cuando el sistema arma un ticket, deberá listar cada línea del pedido en su orden con la cantidad a la
  izquierda seguida de un espacio y el nombre del platillo; debajo, con sangría de 2 espacios, la variante (salvo que
  sea `Regular`) y cada opción elegida en su orden con el prefijo `+ ` (`  + Extra queso`).
- **RF-07**: Si un texto no cabe en el espacio disponible de su renglón, el sistema deberá continuarlo en los
  renglones siguientes con sangría de 2 espacios, cortando entre palabras, y cortando la palabra sólo si ella sola no
  cabe; la continuación nunca deberá invadir la columna de precios.
- **RF-08**: Si la estación del trabajo es Cocina, el ticket no deberá mostrar precios, total, la leyenda de IVA ni
  la forma de pago.

### HU-03: Ticket de Mostrador
Como cajero quiero un ticket con la cuenta completa para entregar el pedido y cobrarlo al recoger.

- **RF-09**: Si la estación del trabajo es Mostrador, el sistema deberá mostrar en el primer renglón de cada línea su
  subtotal alineado a la derecha con formato `$1,234.50`.
- **RF-10**: Si la estación del trabajo es Mostrador, el sistema deberá cerrar la lista con un renglón separador, el
  renglón `TOTAL` con el total del pedido alineado a la derecha, el renglón `IVA incluido: $X` con X = total × 16 /
  116 redondeado a centavos, y el renglón `Pago al recoger en caja`.

### HU-04: Un pedido cancelado no se imprime
Como encargado de sucursal quiero que un pedido cancelado no se imprima si aún no salió su ticket para que la cocina
no prepare algo que ya nadie va a recoger.

- **RF-11**: Mientras el pedido de un trabajo esté `Cancelada`, el sistema no deberá incluir ese trabajo en la cola
  del dispositivo.
- **RF-12**: Si un dispositivo reclama un trabajo cuyo pedido está `Cancelada`, o un trabajo ya `Descartado`, el
  sistema deberá dejar el trabajo `Descartado`, no entregar ningún ticket y responder 409 con el detalle
  `El pedido de este trabajo fue cancelado.`
- **RF-13**: Si al cancelarse el pedido un trabajo ya está `Impreso`, o `Enviado` a un dispositivo con reclamo
  vigente (ese teléfono ya recibió su ticket), el sistema no deberá cambiarlo por la cancelación ni crear ningún
  trabajo adicional.

## Requisitos no funcionales

- **RNF-01**: Armar un ticket deberá ser un cálculo en memoria, sin más consultas que las del reclamo (trabajo,
  pedido con sus líneas y opciones, y datos de la sucursal), y tardar menos de 50 ms.
- **RNF-02**: El sistema no deberá escribir en los registros el contenido del ticket ni el nombre del cliente (Art.
  1.5): sólo identificadores.
- **RNF-03**: El maquetado deberá ser determinista: el mismo pedido, estación y ancho producen exactamente los mismos
  bytes (pruebas de instantánea en 58 y 80 mm).

## Fuera de alcance

- Logotipo, código QR y apertura de cajón (P-23).
- Ticket de "CANCELADO" para pedidos cuyo ticket ya se imprimió.
- Asignar estación a los platillos y separar su contenido entre Cocina y Mostrador.
- Vista previa del ticket en el backoffice y reimpresión (PRN-04).
- La app Android y su conexión Bluetooth (PRN-03a/b).
- Tasa de IVA configurable o distinta de 16 %.

## Preguntas abiertas

- Ninguna
