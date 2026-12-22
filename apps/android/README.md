# App de impresión (Android) — PRN-03a

App del teléfono de la sucursal: se vincula con el servidor, escucha los pedidos nuevos por el hub de tiempo real,
reclama los trabajos de impresión (features 021/022) y manda los tickets ESC/POS a la impresora Bluetooth.

Módulos Gradle:

- `nucleo`: Kotlin/JVM puro con toda la lógica (vinculación, cola, tiempo real, impresoras) detrás de puertos
  inyectables. Todas las pruebas automáticas viven aquí y corren en la JVM.
- `app`: Android. Interfaz Compose, Bluetooth SPP real (`ImpresoraBluetoothSpp`) y almacén cifrado (`AlmacenCifrado`).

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
4. Pulsa «Vincular». Si el servidor lo acepta se abre la pantalla principal; si no, se muestra el motivo.

El código se guarda cifrado (Keystore) y nunca se muestra ni se registra.

## Cómo operar

- **Principal**: estado de conexión con el servidor, impresora Activa, avisos, los últimos 20 resultados y la lista
  «Con fallo» con «Reintentar» (uno) y «Reintentar todos». La pantalla se mantiene encendida mientras está abierta.
- **Impresoras**: la app pide el permiso de Bluetooth y lista las impresoras emparejadas en el teléfono; «Elegir»
  la marca como **Activa** e «Imprimir prueba» manda un ticket de prueba. Sin impresora Activa aparece «Elige una
  impresora para imprimir» y no se imprime nada.
- **Desvincular**: borra la vinculación pero conserva la impresora Activa.
- Si el servidor rechaza el código (por ejemplo, porque se regeneró), la app vuelve a «Vincular» con un aviso.

## Lista de verificación manual (teléfono e impresora reales)

La capa visual no tiene pruebas automáticas; antes de dar por buena una versión, comprueba con un teléfono Android
(8.0 o superior) y una impresora Bluetooth térmica reales:

- [ ] **Emparejar**: empareja la impresora en los ajustes de Bluetooth; en «Impresoras», la app pide el permiso y
      la lista la muestra. Si se deniega el permiso, aparece «Concede el permiso de Bluetooth».
- [ ] **Imprimir prueba**: elige la impresora (queda marcada «Activa») y pulsa «Imprimir prueba»: sale el ticket con
      Ñ y acentos legibles y el corte; la app indica «Prueba enviada».
- [ ] **Pedido nuevo con 2 tickets**: crea un pedido con productos de dos estaciones; salen los 2 tickets, en orden,
      y la pantalla principal los lista como «Impreso».
- [ ] **Apagar la impresora y reintentar**: apágala, crea un pedido; el trabajo aparece en «Con fallo» con su
      motivo. Enciéndela y pulsa «Reintentar» (o «Reintentar todos»): se imprime y sale de la lista.
- [ ] **Regenerar el código**: regenéralo en el backoffice; la app vuelve a «Vincular» con el aviso de que la
      impresora ya no está vinculada. Vincúlala con el código nuevo: la impresora Activa se conserva.
- [ ] **Cerrar y reabrir con pendientes**: con la app cerrada, crea pedidos; al abrirla se imprimen los pendientes y
      la lista «Con fallo» se carga desde el servidor.
- [ ] **Sin impresora Activa**: con la impresora sin elegir aparece «Elige una impresora para imprimir»; al elegirla
      el aviso desaparece y se imprimen los pendientes.
- [ ] **Pantalla siempre encendida**: con la app en la pantalla principal, la pantalla no se apaga; al ir a
      «Impresoras» o salir de la app, vuelve el comportamiento normal.

## Límites de 03a

- Sólo funciona con la app en primer plano: el servicio en segundo plano, las notificaciones y las alertas de fallo
  son de **03b**.
- Vincular con un código QR queda fuera de alcance: el código se pega o se escribe.
- Un trabajo impreso cuyo resultado no pudo informarse al servidor (tras 3 intentos) se avisa en pantalla como
  «Impreso (no se pudo informar: podría reimprimirse)»: al vencer el reclamo (2 min) el servidor lo devuelve a la
  cola y puede imprimirse otra vez.
- Una impresora Activa a la vez y conexión Bluetooth clásica (SPP).
