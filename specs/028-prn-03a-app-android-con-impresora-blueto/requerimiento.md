---
feature: 028-prn-03a-app-android-con-impresora-blueto
estado: borrador
---
# Requerimiento: PRN-03a: app Android con impresora Bluetooth e impresión

## Contexto y propósito

Con la 021 cada pedido confirmado deja en la base de datos un trabajo de impresión por estación (Mostrador y Cocina)
para las impresoras de la sucursal, y con la 022 el reclamo de un trabajo devuelve el ticket ya armado en ESC/POS. Pero
esa cola todavía no tiene quien la consuma: no existe ninguna app. Esta feature implementa PRN-03a del backlog (E4): la
**app Android** que cada sucursal instala en un teléfono (P-17, P-47, P-48). Se vincula con la sucursal, se conecta al
servidor, y cuando entra un pedido reclama sus trabajos y manda los tickets por Bluetooth a la impresora térmica
portátil, sin que nadie toque el teléfono más allá de dejar la app abierta.

La app consume el contrato de la 021 y la 022 tal cual; no cambia el backend ni la web. Cada trabajo es de una
estación, así que un teléfono que atiende las dos imprime los 2 tickets de cada pedido (P-48) sin lógica propia.

Esta historia es el núcleo; PRN-03b añadirá lo que hace falta para operar sin mirar el teléfono: servicio en primer
plano, respaldo con FCM, cola local, alarma sonora y reporte de fallos de hardware al servidor. Hasta entonces la app
funciona con la pantalla encendida y abierta.

Decisiones del usuario:
- **Kotlin nativo**, sólo Android (P-17); iOS queda como historia futura.
- **La app vive en `apps/android/`** y el usuario actualizará `harness.config.json` (ruta de código y `./gradlew
  test` en el comando de pruebas) al aprobar esta spec.
- **Vinculación a mano (opción A):** servidor, restaurante, sucursal y el código pegado del portapapeles. El QR queda
  para una historia futura.
- **Alcance de la recuperación (opción 2):** además de imprimir en vivo, al abrir la app y al reconectar se imprime lo
  pendiente. Lo demás de la recuperación en segundo plano es de 03b.
- **Fallos sólo con reintento manual:** si la impresión falla, el trabajo se informa como `Fallido` y la app no lo
  reintenta sola; el operador usa «Reintentar».
- **Arquitectura A:** un módulo `nucleo` en Kotlin/JVM puro con toda la lógica y un módulo `app` Android fino.

Propuestas sin objeción (el usuario puede corregirlas al revisar):
- La pantalla principal mantiene la pantalla encendida mientras está abierta.
- Si la impresión salió pero no se pudo informar el resultado, se reintenta informarlo hasta 3 veces sin reimprimir; si
  no llega, se avisa y se documenta que el trabajo podría reimprimirse al vencer su reclamo (2 minutos).
- «Desvincular» conserva la impresora Activa elegida; sólo borra la vinculación con el servidor.
- El mínimo es Android 8.0 (API 26).

## Actores

- **Operador de la sucursal:** vincula el teléfono, elige la impresora, lo deja abierto y reintenta lo que falló.
- **App Android (sistema):** escucha el aviso en tiempo real, consulta la cola, reclama, imprime e informa el
  resultado.
- **Servidor (021/022):** guarda la cola, entrega el ticket al reclamar y avisa por el hub de la sucursal.
- **Impresora térmica Bluetooth:** recibe los bytes del ticket por Bluetooth Classic (SPP).

## Historias de usuario

### HU-01: Vincular el teléfono con la sucursal
Como operador quiero vincular el teléfono con mi sucursal escribiendo sus datos y el código de vinculación para que la
app pueda recibir los trabajos de impresión de mi sucursal.

- **RF-01**: Cuando el operador pulse «Vincular» con la dirección del servidor, el restaurante, la sucursal y el código
  de vinculación, el sistema deberá comprobarlos pidiendo la lista de trabajos al servidor con ese código y, si
  responde 200, guardarlos cifrados y pasar a la pantalla principal.
- **RF-02**: Si algún dato está vacío, la dirección no es válida, el servidor responde 401 o 404 o no hay conexión, el
  sistema deberá mostrar un mensaje que lo explique y no guardar nada.
- **RF-03**: El sistema no deberá mostrar el código de vinculación después de vincular ni escribirlo en ningún
  registro; cuando el operador pulse «Desvincular», deberá borrar la vinculación y detener la conexión y la impresión.
- **RF-04**: Si cualquier llamada al servidor responde 401, el sistema deberá borrar la vinculación, detener la
  conexión y la impresión, y llevar al operador a la pantalla de vincular con el aviso «Esta impresora ya no está
  vinculada: vuelve a vincularla».

### HU-02: Elegir y probar la impresora Bluetooth
Como operador quiero elegir cuál de las impresoras emparejadas es la «Activa» y probarla para saber que imprime antes
de que llegue un pedido.

- **RF-05**: Cuando el operador abra la pantalla de impresoras, el sistema deberá listar las impresoras Bluetooth ya
  emparejadas en Android con su nombre; el emparejamiento se hace en los ajustes de Android, no en la app.
- **RF-06**: Cuando el operador elija una impresora de la lista, el sistema deberá guardarla como «Activa», marcarla
  en la lista y conservarla al cerrar y volver a abrir la app.
- **RF-07**: Cuando el operador pulse «Imprimir prueba», el sistema deberá mandar a la impresora Activa un ticket de
  prueba fijo (ESC/POS, CP858, con corte) y mostrar si salió o por qué falló.
- **RF-08**: Si no hay impresora Activa, el Bluetooth está apagado, falta el permiso de Bluetooth o la impresora no
  responde, el sistema deberá mostrar un mensaje claro de qué hacer y no bloquear el resto de la app.

### HU-03: Imprimir automáticamente los pedidos nuevos
Como operador quiero que los tickets de cada pedido nuevo salgan solos por la impresora para no tener que atender el
teléfono.

- **RF-09**: Mientras haya una vinculación y la app esté abierta, el sistema deberá mantener la conexión en tiempo real
  con el servidor y, cuando reciba `NuevoPedidoGuardado`, deberá procesar la cola de impresión.
- **RF-10**: Cuando procese la cola, el sistema deberá pedir la lista de trabajos y, para cada trabajo `Pendiente` o
  `Enviado` (reclamo vencido), uno a la vez y del más antiguo al más reciente, reclamarlo, mandar a la impresora Activa
  los bytes del ticket tal como llegan (base64 decodificado, sin modificarlos) e informar `impreso: true`.
- **RF-11**: Si el servidor responde 409 al reclamar un trabajo (otro dispositivo lo tiene, ya se imprimió o su pedido
  se canceló) o 404, el sistema deberá saltarlo sin mostrar error ni imprimir.
- **RF-12**: Si falla el envío a la impresora, el sistema deberá informar `impreso: false`, registrar el motivo en
  texto corto (p. ej. «Impresora no conectada») para mostrarlo en la lista de fallos y no reintentar el trabajo por su
  cuenta.
- **RF-13**: Si el ticket se imprimió pero falla el informe del resultado por red o error del servidor, el sistema
  deberá reintentar sólo el informe hasta 3 veces con espera creciente, sin volver a imprimir, y avisar al operador si
  no logra informarlo.
- **RF-14**: El sistema deberá procesar la cola en un solo ciclo a la vez: si llega otro aviso mientras corre uno,
  deberá hacer una pasada más al terminar, y no deberá procesar dos veces el mismo trabajo a la vez.
- **RF-15**: Si no hay impresora Activa elegida, el sistema no deberá reclamar ningún trabajo (para no gastar
  intentos) y deberá mostrar en la pantalla principal el aviso «Elige una impresora para imprimir».

### HU-04: Recuperar los pedidos pendientes
Como operador quiero que, si abro la app o se cae la conexión, se impriman los pedidos que entraron mientras tanto para
no perder tickets.

- **RF-16**: Cuando la app se abra con una vinculación y cada vez que la conexión en tiempo real se establezca o se
  restablezca, el sistema deberá procesar la cola de impresión (RF-10).
- **RF-17**: Si la conexión en tiempo real se cae, el sistema deberá reconectarla solo, con espera creciente de 1, 2,
  4, 8, 16 y 30 segundos (30 como máximo), hasta lograrlo o hasta que se desvincule.
- **RF-18**: El sistema no deberá reimprimir por su cuenta los trabajos en estado `Fallido`; sólo se reintentan por
  acción del operador (RF-21).

### HU-05: Ver el estado y reintentar lo que falló
Como operador quiero ver si la app está conectada, qué se imprimió y qué falló para reaccionar a tiempo.

- **RF-19**: Cuando el operador abra la pantalla principal, el sistema deberá mostrar el estado de la conexión
  («Conectado», «Reconectando…» o «Sin conexión»), la impresora Activa y los últimos 20 resultados de la sesión (número
  de orden, estación, hora y «Impreso» o «Falló»).
- **RF-20**: Cuando haya trabajos `Fallido` en el servidor, el sistema deberá listarlos en «Con fallo» con número de
  orden, estación, intentos y, si lo conoce, el motivo; la lista deberá reconstruirse desde el servidor al abrir la app
  y después de cada ciclo.
- **RF-21**: Cuando el operador pulse «Reintentar» en un trabajo de esa lista, o «Reintentar todos», el sistema
  deberá reclamar, imprimir e informar cada trabajo como en RF-10, en orden; si vuelve a fallar, deberá dejarlo en la
  lista con su nuevo motivo.
- **RF-22**: Mientras la pantalla principal esté abierta, el sistema deberá mantener la pantalla del teléfono
  encendida.

## Requisitos no funcionales

- **RNF-01**: El sistema deberá guardar la vinculación cifrada con el almacén seguro de Android, no deberá escribir el
  código de vinculación ni datos personales de clientes en registros, y sólo deberá aceptar HTTP sin cifrar en las
  compilaciones de depuración (Art. 1).
- **RNF-02**: El sistema deberá mandar a la impresora exactamente los bytes del ticket que entrega el servidor, sin
  maquetarlos ni modificarlos.
- **RNF-03**: La lógica de la app (vinculación, cliente del API, tiempo real, ciclo de la cola) deberá poder probarse en
  la JVM sin emulador ni dispositivo, con pruebas `028/RF-NN` ejecutables con `./gradlew test` (Art. 2); lo que
  depende del hardware (Bluetooth real, pantallas) se verifica a mano con una lista documentada.
- **RNF-04**: La app deberá funcionar en Android 8.0 (API 26) o superior y no deberá requerir cambios en el backend ni
  en la web.
- **RNF-05**: El sistema deberá documentar la app según el Art. 5: guía de vinculación y operación, y los términos
  nuevos en los glosarios.

## Fuera de alcance

- Servicio en primer plano, respaldo con FCM, cola local, alarma sonora y reporte de fallos de hardware al servidor
  (PRN-03b).
- Reintentos automáticos de impresiones fallidas.
- Vinculación por QR o enlace.
- Emparejar impresoras desde la app (se hace en los ajustes de Android).
- Reimpresión de pedidos ya impresos (PRN-04).
- iOS.
- Varios teléfonos por sucursal imprimiendo a la vez (lo resuelve el reclamo del servidor, 021).
- Cerrar conexiones de teléfonos dados de baja que ya estaban conectados (limitación conocida de 021, diferida a
  PRN-03).

## Preguntas abiertas

- Ninguna
