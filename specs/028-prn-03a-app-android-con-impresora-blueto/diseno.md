---
feature: 028-prn-03a-app-android-con-impresora-blueto
estado: borrador
---
# Diseño: PRN-03a: app Android con impresora Bluetooth e impresión

## Enfoque elegido y alternativas descartadas

**Elegido (A): núcleo en Kotlin/JVM puro más una capa Android fina.** Toda la lógica (vinculación, cliente del API,
cliente de tiempo real, ciclo de la cola) vive en el módulo `nucleo`, sin dependencias de Android; el módulo `app`
sólo aporta la interfaz, el Bluetooth real y el almacén cifrado. Bluetooth, almacén, reloj y red se inyectan por
interfaces (Art. 3 y 6), así que las pruebas `028/RF-NN` corren en la JVM con `./gradlew test`, sin emulador ni SDK de
Android, que este contenedor no tiene.

Alternativas descartadas:
- **Un solo módulo `app`.** Más simple al inicio, pero las pruebas exigirían Robolectric o un emulador: lentas,
  frágiles y fuera de este entorno.
- **Kotlin Multiplatform.** Sólo tendría sentido con la app de iOS, fuera de alcance (P-17); añade complejidad ahora.
- **MAUI, Flutter o React Native.** Descartadas por el usuario en favor de Kotlin nativo: el Bluetooth Classic (SPP) y
  el servicio en primer plano de 03b son nativos de Android.
- **Maquetar el ticket en la app.** El servidor ya entrega los bytes ESC/POS al reclamar (022); duplicar el maquetado
  en el teléfono repetiría lógica.

## Arquitectura

```
apps/android/
  nucleo/   (Kotlin/JVM: lógica y puertos)        app/   (Android: interfaz y adaptadores)
```

Flujo de un pedido nuevo:

```
Hub SignalR ── NuevoPedidoGuardado ──► ProcesadorCola.solicitarCiclo()
                                            │ (un ciclo a la vez, RF-14)
        ClienteImpresionApi.listarTrabajos ◄┘
            │ por cada trabajo Pendiente/Enviado, en orden
            ├─ reclamar ─► { ticket base64 }          (409/404 → saltar)
            ├─ ImpresoraPuerto.imprimir(bytes)        (falla → impreso=false)
            └─ informarResultado(impreso)             (3 reintentos del informe)
```

El mismo ciclo corre al abrir la app y cada vez que el hub (re)conecta. Un 401 en cualquier llamada limpia la
vinculación y lleva a la pantalla de vincular. La cola del servidor es la fuente de verdad: la app no guarda trabajos
(la cola local es de 03b).

Contrato consumido (021/022, sin cambios): cabecera `X-Codigo-Dispositivo` en `GET …/impresion/trabajos`,
`POST …/trabajos/{id}/reclamo` (responde `ticket` en base64), `POST …/trabajos/{id}/resultado` con `{ "impreso": bool }`,
y el hub `…/impresion/tiempo-real` con el evento `NuevoPedidoGuardado { pedidoId }`. La lista del servidor ya incluye
sólo trabajos `Pendiente`, `Fallido` o `Enviado` con reclamo vencido, de las estaciones de la impresora.

Dependencias: OkHttp (HTTP y `MockWebServer` en pruebas), kotlinx.serialization (JSON), kotlinx.coroutines,
`com.microsoft.signalr` (cliente oficial de SignalR para Java, sin dependencias de Android; admite cabeceras propias).

## Componentes

**Módulo `nucleo`**

- **`Vinculacion`** (datos): `servidor`, `restaurante`, `sucursal`, `codigo`. Puerto **`AlmacenVinculacion`**
  (`leer()`, `guardar()`, `borrar()`) y **`AlmacenPreferencias`** (impresora Activa: `leerActiva()`, `guardarActiva()`).
  Cubre: RF-03, RF-06
- **`ServicioVinculacion`**: `vincular(datos): ResultadoVinculacion` valida los campos (no vacíos, URL `https` o
  `http` válida, sin barra final), llama a `listarTrabajos` y, si es 200, guarda; mapea 401/404/red a mensajes;
  `desvincular()` borra y detiene. Cubre: RF-01, RF-02, RF-03
- **`ClienteImpresionApi`**: `listarTrabajos()`, `reclamar(id)`, `informarResultado(id, impreso)` sobre OkHttp con la
  cabecera del código; traduce 401 a `NoAutorizado`, 409/404 a `Conflicto`/`NoEncontrado`, y cualquier otro fallo a
  `ErrorRed`; nunca registra el código. Cubre: RF-01, RF-10, RF-11, RF-13
- **`ClienteTiempoReal`**: abre el hub con `com.microsoft.signalr` y la cabecera del código; emite un `Flow<Unit>` por
  cada `NuevoPedidoGuardado` y un `Flow<EstadoConexion>`; reconecta con 1, 2, 4, 8, 16 y 30 s (tope) hasta tener éxito
  o hasta `detener()`. Cubre: RF-09, RF-16, RF-17
- **`ImpresoraPuerto`**: `imprimir(bytes)` lanza `ErrorImpresora(motivo)` con motivos tipados (`NoConectada`,
  `NoEmparejada`, `PermisoDenegado`, `ErrorEnvio`); `listarEmparejadas()`. Interfaz; la implementa `app`.
  Cubre: RF-05, RF-07, RF-08, RF-12
- **`ProcesadorCola`**: `solicitarCiclo()`, un `Mutex` y una bandera de repetición (RF-14); `ciclo()` sin impresora
  Activa no reclama y publica el aviso (RF-15); con ella, lista, separa `Fallido` (a la lista «Con fallo», RF-18/20) y
  procesa `Pendiente`/`Enviado` en orden (RF-10), con un conjunto de ids en curso; por trabajo: reclamar, imprimir,
  informar (el informe se reintenta 3 veces con espera creciente sin reimprimir, RF-13); `reintentar(id)` y
  `reintentarTodos()` ejecutan el mismo paso por trabajo (RF-21); ante `NoAutorizado` limpia la vinculación y publica el
  evento de re-vincular. Cubre: RF-04, RF-10, RF-11, RF-12, RF-13, RF-14, RF-15, RF-16, RF-18, RF-20, RF-21
- **`TicketPrueba`**: construye los bytes fijos del ticket de prueba (`1B 40 1B 74 13`, texto con Ñ y acentos en
  CP858, `1D 56 42 03`) y `ProbarImpresora.imprimirPrueba()` lo manda a la Activa y devuelve el resultado. Cubre: RF-07,
  RF-08
- **`EstadoApp`**: `StateFlow` con estado de conexión, impresora Activa, aviso, últimos 20 resultados de la sesión y
  lista «Con fallo» con motivos conocidos. Cubre: RF-19, RF-20
- **`Orquestador`**: une todo al abrir: con vinculación arranca `ClienteTiempoReal` y pide un ciclo (al abrir y en
  cada conexión); sin ella muestra la pantalla de vincular; se detiene al desvincular o al recibir 401. Cubre: RF-04,
  RF-09, RF-16

**Módulo `app` (Android)**

- **`ImpresoraBluetoothSpp`**: implementa `ImpresoraPuerto` con `BluetoothAdapter`, socket RFCOMM (UUID SPP
  `00001101-0000-1000-8000-00805F9B34FB`), `BLUETOOTH_CONNECT` (API 31+) y escritura de bytes; traduce excepciones a
  los motivos tipados. Cubre: RF-05, RF-07, RF-08, RF-12 (verificación manual)
- **`AlmacenCifrado`**: implementa `AlmacenVinculacion` y `AlmacenPreferencias` con EncryptedSharedPreferences.
  Cubre: RF-03, RF-06, RNF-01 (verificación manual)
- **Interfaz (Jetpack Compose)**: pantalla de vincular (cuatro campos y «Pegar código»), de impresoras (lista, marca
  de Activa, «Imprimir prueba»), principal (estado, últimos resultados, «Con fallo» con «Reintentar» y «Reintentar
  todos») y navegación; `FLAG_KEEP_SCREEN_ON` en la principal; solicitud del permiso de Bluetooth.
  Cubre: RF-01, RF-02, RF-04, RF-05, RF-06, RF-07, RF-08, RF-15, RF-19, RF-20, RF-21, RF-22 (verificación manual)
- **Compilación**: Gradle (Kotlin DSL) con wrapper, `minSdk` 26, `network_security_config` que permite HTTP en claro sólo
  en `debug`. Cubre: RNF-01, RNF-04

**Documentación (Art. 5, RNF-05):** `apps/android/README.md` (compilar, vincular, operar y la lista de verificación
manual en teléfono con impresora real); `docs/context/architecture-map.md` y `docs/context/glossary.md` con «app de
impresión», «vinculación», «impresora Activa», «SPP» y «ciclo de la cola».

## Datos

- **En el teléfono (cifrado):** servidor, restaurante, sucursal y código de vinculación; y la impresora Activa
  (dirección y nombre). No hay base de datos local.
- **En memoria:** estado de conexión, últimos 20 resultados, motivos de fallo de la sesión y el conjunto de trabajos en
  curso. Se pierden al cerrar la app; la lista «Con fallo» se reconstruye desde el servidor (sin motivo si fue de una
  sesión anterior).
- **Servidor:** sin cambios de datos ni de contrato.

## Manejo de errores

- **401 en cualquier llamada o al conectar el hub:** se borra la vinculación, se detiene todo y se avisa «Esta
  impresora ya no está vinculada: vuelve a vincularla» (RF-04). Es el único caso en que se pierde la vinculación.
- **Vincular:** campos vacíos, URL inválida, 401, 404 o sin red muestran un mensaje y no guardan nada (RF-02).
- **Reclamo 409 o 404:** el trabajo se salta en silencio (RF-11). El 409 de pedido cancelado deja el trabajo
  `Descartado` en el servidor.
- **Impresión fallida:** `impreso: false`, motivo breve y fila en «Con fallo»; sin reintento propio (RF-12, RF-18).
- **Informe de resultado fallido:** hasta 3 reintentos del informe sin reimprimir; si se agotan se avisa y se
  documenta el riesgo de duplicado al vencer el reclamo (2 min) (RF-13). El 409 «no está reclamado por este
  dispositivo» al informar se toma como terminado, sin reintentos.
- **Error de red o 5xx al listar o reclamar:** se corta el ciclo, el estado pasa a «Sin conexión» y el siguiente
  aviso o reconexión del hub lanza otro ciclo.
- **Sin impresora Activa:** no se reclama nada y se muestra el aviso (RF-15). **Bluetooth apagado o sin permiso:** error
  tipado con mensaje de qué hacer (RF-08).
- **Hub caído:** reconexión con espera creciente; mientras tanto el estado dice «Reconectando…» (RF-17).
- **Logs:** nunca incluyen el código de vinculación, la URL con credenciales ni datos de clientes (RNF-01).

## Estrategia de pruebas

Pruebas del módulo `nucleo` con JUnit y coroutines de prueba, con `MockWebServer` para el API, un hub simulado detrás
de `ClienteTiempoReal`, una `ImpresoraPuerto` falsa y almacenes en memoria. Se ejecutan con `./gradlew test` (RNF-03).

- **Vinculación:**
  - `028/RF-01: vincula y guarda cifrado cuando el servidor responde 200`
  - `028/RF-02: no guarda con datos vacíos, URL inválida, 401, 404 o sin red`
  - `028/RF-03: desvincular borra la vinculación y el código no aparece en los registros`
  - `028/RF-04: un 401 limpia la vinculación y detiene el ciclo`
- **Impresora:**
  - `028/RF-05: lista las impresoras emparejadas`
  - `028/RF-06: la impresora Activa se guarda y se recupera`
  - `028/RF-07: imprimir prueba manda los bytes fijos y informa el resultado`
  - `028/RF-08: sin Activa, sin Bluetooth o sin permiso devuelve el mensaje correspondiente`
- **Ciclo de la cola:**
  - `028/RF-09: un NuevoPedidoGuardado dispara el ciclo`
  - `028/RF-10: reclama, imprime los bytes tal cual e informa impreso true, en orden y uno a la vez`
  - `028/RF-11: un 409 o un 404 al reclamar se salta sin imprimir`
  - `028/RF-12: una impresión fallida informa impreso false con motivo y no se reintenta sola`
  - `028/RF-13: si falla el informe se reintenta sólo el informe, 3 veces, sin reimprimir`
  - `028/RF-14: dos avisos seguidos no solapan ciclos y un trabajo no se procesa dos veces`
  - `028/RF-15: sin impresora Activa no reclama ningún trabajo y muestra el aviso`
- **Recuperación:**
  - `028/RF-16: procesa la cola al abrir y en cada conexión del hub`
  - `028/RF-17: reconecta con espera 1, 2, 4, 8, 16, 30 s y se detiene al desvincular`
  - `028/RF-18: los trabajos Fallido no se reimprimen en el ciclo`
- **Estado y reintentos:**
  - `028/RF-19: el estado expone conexión, impresora y los últimos 20 resultados`
  - `028/RF-20: la lista «Con fallo» sale de los Fallido del servidor con motivo si se conoce`
  - `028/RF-21: reintentar y reintentar todos reclaman, imprimen e informan en orden`
- **Lo que no se prueba en JVM:** RF-22 (pantalla encendida), el socket Bluetooth real, el almacén cifrado y la
  interfaz. Su verificación es la lista manual de `apps/android/README.md`, que el usuario ejecuta con un teléfono y una
  impresora reales antes de `/aceptar`, y el compilado del APK de depuración.
- **Tests contractuales:** una prueba lee el ejemplo del reclamo documentado en `docs/context/http/impresion.http`
  (`ticket` en base64) y comprueba que el cliente lo decodifica y lo entrega a la impresora sin cambios (RNF-02).
