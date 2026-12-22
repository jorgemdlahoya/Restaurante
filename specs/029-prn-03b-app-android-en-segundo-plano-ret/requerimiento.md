---
feature: 029-prn-03b-app-android-en-segundo-plano-ret
estado: borrador
---
# Requerimiento: PRN-03b: app Android en segundo plano, retención y alertas

## Contexto y propósito

La 028 (PRN-03a) dejó la app Android imprimiendo sola los pedidos nuevos, pero sólo mientras la pantalla principal
está abierta y el teléfono encendido. Si la impresora está apagada o fuera de alcance, el trabajo queda `Fallido` y
espera a que alguien pulse «Reintentar». Esta feature implementa la parte de la app de PRN-03b del backlog (E4): que la
sucursal pueda **operar sin que nadie mire el teléfono** y que **ningún ticket se pierda en silencio**.

Para eso la app imprime desde un servicio en primer plano que arranca solo al encender el teléfono, retiene los
trabajos cuando la impresora no está disponible y los imprime al volver, hace sonar una alarma cuando algo requiere
atención, y guarda en el teléfono un registro de los fallos de hardware y de conexión.

Decisiones del usuario:
- **Sólo la parte de la app.** El reporte de fallos al servidor (endpoint, tabla y vista web) y el respaldo con FCM
  quedan como features propias, más adelante. Esta feature no cambia el backend ni la web.
- **Retener y reintentar solo (opción A).** Si la impresora no está disponible (apagada, fuera de alcance, Bluetooth
  apagado, sin permiso o sin papel), la app no reclama nada: los trabajos siguen `Pendiente` en el servidor
  («pendiente de impresión»), suena la alarma y se imprimen solos al volver la impresora. Sólo lo que falla a mitad de
  envío, con la impresora ya conectada, queda `Fallido` con reintento manual, como en la 028.
- **Alarma:** suena con trabajos retenidos, con trabajos `Fallido` o con más de 2 minutos sin conexión con el
  servidor; no suena si la impresora no está disponible pero no hay nada que imprimir. Suena en bucle con volumen de
  alarma, aun con el teléfono en silencio; se calla sola al resolverse y «Silenciar» la calla 5 minutos.
- **Arranque al encender el teléfono** si está vinculado.
- **Arquitectura A:** el motor de la 028 pasa a un servicio en primer plano; la lógica nueva va en `nucleo`.

Propuestas sin objeción (el usuario puede corregirlas al revisar):
- La pantalla principal deja de mantener la pantalla encendida (reemplaza 028/RF-22): con el servicio ya no hace falta
  y gasta batería.
- No hay base de datos local de trabajos: el servidor sigue siendo la fuente de verdad. Lo único que se guarda en el
  teléfono es el registro de fallos (los últimos 200 eventos), que queda listo para enviarlo al servidor en otra
  feature.
- Con trabajos retenidos la app reintenta cada 10 segundos; sin trabajos, comprueba la impresora cada 60 segundos
  sólo para mostrar su estado.
- La comprobación del papel usa la consulta estándar ESC/POS `DLE EOT`; si la impresora no la contesta, se imprime
  igual.
- «Desvincular» conserva el registro de fallos.

## Actores

- **Operador de la sucursal:** vincula el teléfono, lo deja en su sitio, atiende la alarma (enciende la impresora,
  pone papel, pulsa «Reintentar» o «Silenciar») y consulta el registro.
- **App Android (sistema):** mantiene el servicio, comprueba la impresora, retiene e imprime los trabajos, hace sonar
  la alarma y anota los fallos.
- **Android:** arranca la app al encender, puede dormirla si no está excluida de la optimización de batería y muestra
  las notificaciones.
- **Servidor (021/022):** sin cambios; guarda la cola y avisa por el hub.
- **Impresora térmica Bluetooth:** recibe los tickets y, si la admite, contesta la consulta de estado del papel.

## Historias de usuario

### HU-01: Seguir imprimiendo en segundo plano
Como operador quiero que la app siga imprimiendo con la pantalla apagada, con la app cerrada y después de reiniciar el
teléfono para no tener que atenderlo.

- **RF-01**: Cuando haya una vinculación (al vincular, al abrir la app o al encender el teléfono), el sistema deberá
  ejecutar la conexión en tiempo real y el ciclo de la cola de la 028 dentro de un servicio en primer plano que siga
  activo aunque se cierre la app o se apague la pantalla.
- **RF-02**: Mientras el servicio esté activo, el sistema deberá mostrar una notificación fija con el estado de la
  conexión, el nombre de la impresora Activa con su disponibilidad («Lista», «No disponible», «Sin papel» o «Sin
  comprobar») y el número de tickets retenidos; al tocarla deberá abrir la app.
- **RF-03**: Cuando el teléfono termine de encender y haya una vinculación guardada, el sistema deberá arrancar el
  servicio sin que nadie abra la app.
- **RF-04**: Cuando el operador pulse «Desvincular» o un 401 borre la vinculación, el sistema deberá detener el
  servicio y la alarma y retirar sus notificaciones.
- **RF-05**: Mientras la app no esté excluida de la optimización de batería, el sistema deberá mostrar en la pantalla
  principal el aviso «Android puede pausar la impresión: excluye la app de la optimización de batería» con un botón
  que abra la solicitud de exclusión, y deberá abrir esa solicitud una vez al terminar de vincular.
- **RF-06**: Si en Android 13 o superior falta el permiso de notificaciones, el sistema deberá pedirlo al abrir la
  pantalla principal y, mientras falte, mostrar el aviso «Sin permiso de notificaciones no verás el estado ni la
  alarma fuera de la app».
- **RF-07**: Mientras la pantalla principal esté abierta, el sistema no deberá forzar que la pantalla del teléfono
  siga encendida (reemplaza 028/RF-22).

### HU-02: Retener los tickets cuando la impresora no está disponible
Como operador quiero que, si la impresora está apagada, lejos o sin papel, los tickets esperen y salgan solos al
arreglarla para no perder ninguno ni tener que reintentarlos a mano.

- **RF-08**: Cuando un ciclo encuentre trabajos `Pendiente` o `Enviado` (reclamo vencido), el sistema deberá abrir la
  conexión con la impresora Activa antes de reclamar el primero; si no puede (apagada, fuera de alcance, Bluetooth
  apagado, no emparejada o sin permiso), no deberá reclamar ningún trabajo y deberá contarlos como retenidos.
- **RF-09**: Antes de reclamar cada trabajo, el sistema deberá consultar el estado del papel a la impresora (`10 04
  04`, espera máxima de 1 segundo); si contesta que no hay papel, no deberá reclamar ese trabajo ni los siguientes y
  deberá contarlos como retenidos; si no contesta o la respuesta no se entiende, deberá seguir e imprimir.
- **RF-10**: Mientras haya trabajos retenidos, el sistema deberá repetir el ciclo cada 10 segundos y, cuando la
  impresora vuelva a estar disponible, imprimirlos en el orden del servidor, una sola vez cada uno.
- **RF-11**: Si el envío a la impresora falla después de reclamar el trabajo, el sistema deberá informarlo `impreso:
  false` y dejarlo en «Con fallo» con reintento manual, como en la 028, y deberá volver a comprobar la impresora (RF-08)
  antes de reclamar el siguiente.
- **RF-12**: Mientras el servicio esté activo sin trabajos esperando, el sistema deberá comprobar cada 60 segundos la
  disponibilidad y el papel de la impresora Activa sólo para mostrarlos en la notificación, sin reclamar nada ni hacer
  sonar la alarma.

### HU-03: Avisar con una alarma cuando algo requiere atención
Como operador quiero que el teléfono suene cuando no se puede imprimir o se pierde la conexión para enterarme aunque
no lo esté mirando.

- **RF-13**: Cuando haya trabajos retenidos, haya trabajos en «Con fallo» o la conexión con el servidor lleve más de 2
  minutos sin estar «Conectado», el sistema deberá hacer sonar la alarma en bucle con el volumen de alarma (aunque el
  teléfono esté en silencio) y mostrar una notificación de alerta y un aviso en la pantalla principal con el motivo y
  el botón «Silenciar».
- **RF-14**: Cuando ya no se cumpla ninguna de las situaciones de RF-13, el sistema deberá detener el sonido y retirar
  la notificación de alerta y el aviso.
- **RF-15**: Cuando el operador pulse «Silenciar», el sistema deberá callar el sonido durante 5 minutos manteniendo la
  alerta visual y, si al terminar sigue alguna situación de RF-13, volver a sonar.
- **RF-16**: Si la impresora no está disponible o no tiene papel pero no hay trabajos esperando ni en «Con fallo», y
  la conexión está bien, el sistema no deberá hacer sonar la alarma; sólo lo mostrará en la notificación fija.

### HU-04: Consultar el registro de fallos
Como operador quiero ver cuándo falló la impresora o la conexión para entender qué pasó mientras no miraba.

- **RF-17**: Cuando la impresora pase a no disponible (con su motivo) o a sin papel, vuelva a estar lista, falle un
  envío, o la conexión con el servidor se pierda o se restablezca, el sistema deberá anotar en el registro local un
  evento con fecha, hora y motivo; sólo los cambios, no cada reintento.
- **RF-18**: El sistema deberá conservar en el registro los últimos 200 eventos, también al cerrar la app, al
  reiniciar el teléfono y al desvincular, sin incluir el código de vinculación ni datos de clientes.
- **RF-19**: Cuando el operador abra la pantalla «Registro», el sistema deberá listar los eventos del más reciente al
  más antiguo con fecha, hora y motivo.

## Requisitos no funcionales

- **RNF-01**: La lógica nueva (comprobación de la impresora, retención, política de alarma, registro de fallos y
  arranque del motor) deberá poder probarse en la JVM sin emulador ni dispositivo, con pruebas `029/RF-NN` ejecutables
  con `./gradlew :nucleo:test` (Art. 2); lo que depende de Android (servicio, arranque al encender, sonido,
  notificaciones, batería, permisos y pantallas) se verificará a mano con la lista documentada.
- **RNF-02**: La app deberá seguir funcionando en Android 8.0 (API 26) o superior, declarar el servicio con el tipo
  `connectedDevice` exigido desde Android 14, y no deberá requerir cambios en el backend ni en la web.
- **RNF-03**: El registro de fallos, la notificación y los logs no deberán contener el código de vinculación ni datos
  de clientes (Art. 1).
- **RNF-04**: El sistema deberá seguir mandando a la impresora exactamente los bytes del ticket del servidor; la
  consulta del papel no deberá mezclarse con los bytes del ticket.
- **RNF-05**: El sistema deberá documentar el funcionamiento en segundo plano, la alarma y el registro en
  `apps/android/README.md` (con su lista de verificación manual) y los términos nuevos en los glosarios (Art. 5).

## Fuera de alcance

- Envío de los fallos de hardware al servidor (endpoint, tabla y vista en la web): feature propia más adelante.
- Respaldo con notificaciones push de FCM: feature propia más adelante.
- Base de datos local de trabajos o impresión sin conexión con el servidor.
- Reintento automático de los trabajos `Fallido` (siguen con reintento manual).
- Detectar falta de papel a mitad de un ticket o en impresoras que no contestan `DLE EOT`.
- Configurar los tiempos (10 s, 60 s, 2 min, 5 min) o el sonido desde la app.
- iOS.

## Preguntas abiertas

- Ninguna
