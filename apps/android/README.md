# App de impresión (Android) — PRN-03a y PRN-03b

App del teléfono de la sucursal: se vincula con el servidor, escucha los pedidos nuevos por el hub de tiempo real,
reclama los trabajos de impresión (features 021/022) y manda los tickets ESC/POS a la impresora Bluetooth. Desde la
029 lo hace en segundo plano, retiene los tickets si la impresora no está disponible, avisa con una alarma y guarda un
registro local de fallos.

Módulos Gradle:

- `nucleo`: Kotlin/JVM puro con toda la lógica (vinculación, cola, tiempo real, impresoras, retención, alarma y
  registro) detrás de puertos inyectables. Todas las pruebas automáticas viven aquí y corren en la JVM.
- `app`: Android. Interfaz Compose, servicio en primer plano (`ServicioImpresion`), arranque al encender
  (`ReceptorArranque`), sonido (`SonidoAlarma`), Bluetooth SPP real (`ImpresoraBluetoothSpp`), almacén cifrado
  (`AlmacenCifrado`) y archivo del registro (`AlmacenEventosArchivo`).

## Cómo compilar

Requisitos: JDK 17 y el SDK de Android (plataforma 35). Indica el SDK con `ANDROID_HOME`/`ANDROID_SDK_ROOT` o con
`sdk.dir=…` en `apps/android/local.properties`. Sin SDK, el módulo `app` no se incluye en el build.

```bash
cd apps/android
./gradlew :nucleo:test            # pruebas automáticas (no necesita el SDK)
./gradlew :app:assembleDebug      # APK de depuración (necesita el SDK)
```

El APK queda en `app/build/outputs/apk/debug/`. La variante `debug` permite HTTP en claro para servidores de
desarrollo; `release` exige HTTPS.

## Cómo vincular

1. En el backoffice, abre la impresora de la sucursal y genera su **código de vinculación**: son **43 caracteres** y
   se muestra **una sola vez**; si se pierde o se regenera, el anterior deja de valer.
2. En el teléfono abre la app: aparece «Vincular impresora».
3. Rellena servidor (p. ej. `https://mi-servidor`), restaurante y sucursal (los slugs de las direcciones del
   backoffice) y pulsa «Pegar código» tras copiarlo (el campo lo muestra enmascarado) o escríbelo.
4. Pulsa «Vincular». Si el servidor lo acepta se abre la pantalla principal y, una vez, la solicitud de exclusión de
   la optimización de batería; si no, se muestra el motivo.

El código se guarda cifrado (Keystore) y nunca se muestra ni se registra.

## Cómo operar

- **Principal**: estado de conexión con el servidor, impresora Activa y su disponibilidad («Lista», «No disponible»,
  «Sin papel» o «Sin comprobar»), tickets retenidos, la alarma con sus motivos y «Silenciar», avisos, los últimos 20
  resultados y la lista «Con fallo» con «Reintentar» (uno) y «Reintentar todos». La app ya no fuerza la pantalla
  encendida.
- **Impresoras**: la app pide el permiso de Bluetooth y lista las impresoras emparejadas en el teléfono; «Elegir»
  la marca como **Activa** e «Imprimir prueba» manda un ticket de prueba. Sin impresora Activa aparece «Elige una
  impresora para imprimir» y no se imprime nada.
- **Registro**: los fallos de impresora y de conexión, del más reciente al más antiguo.
- **Desvincular**: detiene el servicio y la alarma y borra la vinculación, pero conserva la impresora Activa y el
  registro.
- Si el servidor rechaza el código (por ejemplo, porque se regeneró), la app vuelve a «Vincular» con un aviso.

## Segundo plano

Mientras hay vinculación, un servicio en primer plano (tipo `connectedDevice`) mantiene la conexión y la cola con la
pantalla apagada o la app cerrada. Muestra una notificación fija «Impresión · {estado de la conexión}» con la
impresora, su disponibilidad y los tickets retenidos; al tocarla abre la app. El servicio arranca al vincular, al
abrir la app, al encender el teléfono y tras actualizar la app.

- **Retención**: si la impresora está apagada, fuera de alcance, sin Bluetooth, sin permiso o sin papel, la app no
  reclama los trabajos: siguen pendientes en el servidor, se reintenta cada 10 segundos y salen solos al volver la
  impresora. Lo que falla a mitad de envío queda en «Con fallo» con reintento manual. Sin trabajos, la impresora se
  comprueba cada 60 segundos sólo para mostrar su estado.
- **Optimización de batería**: excluye la app (la pantalla principal lo avisa y ofrece el botón); si no, Android puede
  pausar la impresión. Algunos fabricantes tienen además su propio ahorro de energía que hay que desactivar.
- **Notificaciones** (Android 13+): la app pide el permiso al abrir la pantalla principal; sin él no verás el estado
  ni la alarma fuera de la app.
- **Teléfono con PIN**: tras reiniciar, el servicio arranca después del primer desbloqueo. Si el teléfono se queda en
  la pantalla de bloqueo sin desbloquear, no imprime.
- **Permiso `CHANGE_NETWORK_STATE`**: la app lo declara (se concede al instalar) porque Android 14+ exige un permiso
  de dispositivo o de red ya concedido para que el servicio `connectedDevice` pueda arrancar al encender el teléfono
  antes de conceder el permiso de Bluetooth.

## Alarma

Suena en bucle con el **volumen de alarma** (aunque el teléfono esté en silencio) y muestra una notificación de alerta
y un aviso en pantalla cuando hay tickets retenidos, hay trabajos en «Con fallo» o la conexión con el servidor lleva
más de 2 minutos sin estar «Conectado». Se calla sola al resolverse. «Silenciar» (en la pantalla o en la
notificación) la calla 5 minutos sin quitar la alerta.

- Una impresora apagada o sin papel sin tickets esperando no hace sonar la alarma.
- Si «No molestar» está configurado para silenciar también las alarmas, sólo queda la alerta visual.
- Sube el volumen de alarma del teléfono: con él a cero no se oye.

## Registro de fallos

Guarda en el teléfono los últimos 200 eventos (impresora no disponible con su motivo, sin papel, lista de nuevo, error
de envío, conexión perdida y restablecida), sólo los cambios. Se conserva al cerrar la app, reiniciar el teléfono y
desvincular. No contiene el código de vinculación, los tickets ni datos de clientes, y no se envía al servidor.

## Lista de verificación manual (teléfono e impresora reales)

La capa visual y el servicio no tienen pruebas automáticas; antes de dar por buena una versión, comprueba con un
teléfono Android (8.0 o superior) y una impresora Bluetooth térmica reales:

- [ ] **Emparejar**: empareja la impresora en los ajustes de Bluetooth; en «Impresoras», la app pide el permiso y
      la lista la muestra. Si se deniega el permiso, aparece «Concede el permiso de Bluetooth».
- [ ] **Imprimir prueba**: elige la impresora (queda marcada «Activa») y pulsa «Imprimir prueba»: sale el ticket con
      Ñ y acentos legibles y el corte; la app indica «Prueba enviada».
- [ ] **Permisos y batería**: tras vincular se abre la solicitud de exclusión de batería; en Android 13+ se pide el
      permiso de notificaciones. Rechaza ambos: aparecen sus dos avisos; concédelos y desaparecen.
- [ ] **Pedido nuevo con 2 tickets**: crea un pedido con productos de dos estaciones; salen los 2 tickets, en orden,
      y la pantalla principal los lista como «Impreso».
- [ ] **Sin wifi**: apaga el wifi, entra 3 pedidos y vuelve a encenderlo: salen los 3 pedidos, una sola vez, con 2
      tickets cada uno. Si pasan más de 2 minutos sin conexión, suena la alarma.
- [ ] **Sin papel**: quita el papel y crea un pedido: alarma «Impresora sin papel: …» y tickets retenidos; al ponerlo
      salen solos.
- [ ] **Impresora apagada**: apágala y crea pedidos: tickets retenidos y alarma; enciéndela: salen solos, una vez.
- [ ] **Silenciar**: con la alarma sonando, pulsa «Silenciar»: calla 5 minutos, la alerta sigue visible y después
      vuelve a sonar si no se resolvió.
- [ ] **Reiniciar el teléfono**: sin abrir la app (tras el primer desbloqueo si tiene PIN) aparece la notificación
      fija y vuelve a imprimir.
- [ ] **30 minutos en segundo plano** con la pantalla apagada: sigue imprimiendo. En Android 14+ el bloqueo de wifi
      de alto rendimiento puede no tener efecto con la pantalla apagada: deja el teléfono cargando y comprueba que un
      pedido hecho pasados los 30 minutos se imprime.
- [ ] **Cierre forzado por el sistema**: sin excluir la app de la optimización de batería, provoca que el sistema
      la detenga (p. ej. con el ahorro de energía del fabricante): el servicio vuelve solo (reaparece la
      notificación fija) o, al abrir la app, se ve el aviso de batería.
- [ ] **Sin poder pasar a primer plano**: cuando Android niega el primer plano al servicio (p. ej. al recrearlo en
      segundo plano; en `adb logcat` sale «no se pudo pasar a primer plano»), el servicio se detiene limpiamente y
      la app no se cierra con error.
- [ ] **Registro**: la pantalla «Registro» muestra los fallos anteriores con fecha, hora y motivo.
- [ ] **Desvincular**: desaparecen la notificación fija y la alarma.
- [ ] **Regenerar el código**: regenéralo en el backoffice; la app vuelve a «Vincular» con el aviso de que la
      impresora ya no está vinculada. Vincúlala con el código nuevo: la impresora Activa se conserva.
- [ ] **Sin impresora Activa**: con la impresora sin elegir aparece «Elige una impresora para imprimir»; al elegirla
      el aviso desaparece y se imprimen los pendientes.
- [ ] **Pantalla**: con la app en la pantalla principal, la pantalla se apaga según los ajustes del teléfono.

## Límites

- Los fallos no se envían al servidor y no hay respaldo con notificaciones push (FCM).
- La falta de papel sólo se detecta antes de cada ticket y en impresoras que contestan `DLE EOT`; si no contestan, se
  imprime igual.
- Vincular con un código QR queda fuera de alcance: el código se pega o se escribe.
- Un trabajo impreso cuyo resultado no pudo informarse al servidor (tras 3 intentos) se avisa en pantalla como
  «Impreso (no se pudo informar: podría reimprimirse)»: al vencer el reclamo (2 min) el servidor lo devuelve a la
  cola y puede imprimirse otra vez.
- Una impresora Activa a la vez y conexión Bluetooth clásica (SPP).
