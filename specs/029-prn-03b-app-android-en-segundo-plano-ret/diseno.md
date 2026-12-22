---
feature: 029-prn-03b-app-android-en-segundo-plano-ret
estado: borrador
---
# Diseño: PRN-03b: app Android en segundo plano, retención y alertas

## Enfoque elegido y alternativas descartadas

**Elegido (A): el motor de la 028 pasa a un servicio en primer plano; la lógica nueva va en `nucleo`.** El
`Orquestador`, el `ProcesadorCola` y el `ClienteTiempoReal` dejan de depender de la pantalla: los arranca un
`MotorImpresion` que vive en la `Application` y que un `Service` de Android en primer plano mantiene activo. La pantalla
sólo observa su estado. La comprobación de la impresora, la retención, la política de alarma y el registro de fallos son
clases de Kotlin/JVM puro en `nucleo`, con reloj y puertos inyectados (Art. 3), probadas con `./gradlew :nucleo:test` y
tiempo virtual de coroutines. El módulo `app` aporta el servicio, el arranque al encender, el sonido, las
notificaciones, la exclusión de batería, el archivo del registro y la pantalla «Registro».

Alternativas descartadas:
- **Consultas periódicas con WorkManager.** Android limita las tareas periódicas a una cada 15 minutos: los tickets
  saldrían tarde.
- **Despertar con AlarmManager cada minuto, sin servicio fijo.** Android 12+ restringe las alarmas exactas y el hub de
  tiempo real se cortaría entre despertares; más frágil que A sin ninguna ventaja.
- **Cola local de trabajos en el teléfono.** Con la regla de retener sin reclamar, los trabajos esperan `Pendiente` en
  el servidor, que sigue siendo la fuente de verdad; una base local duplicaría estado y abriría la puerta a
  imprimir dos veces.
- **Reclamar y, si la impresora no está, no informar el resultado** (dejar vencer el reclamo de 2 minutos). Retrasa la
  impresión al volver la impresora y deja el trabajo `Enviado` sin motivo visible; comprobar antes de reclamar es más
  claro.

## Arquitectura

```
Android ─ BOOT_COMPLETED ─► ReceptorArranque ─┐
MainActivity (vincular / abrir) ──────────────┼─► ServicioImpresion (foreground, connectedDevice)
                                              │       │ notificación fija ◄── TextoNotificacion
                                              │       │ notificación de alerta + SonidoAlarma ◄── PoliticaAlarma
                                              ▼       ▼
                                   AppImpresion.motor: MotorImpresion (nucleo)
                                     ├─ Orquestador (028) ── ClienteTiempoReal / ProcesadorCola
                                     ├─ ProgramadorComprobaciones (10 s con retenidos, 60 s sin trabajos)
                                     ├─ PoliticaAlarma (retenidos, «Con fallo», 2 min sin servidor, silencio 5 min)
                                     └─ ObservadorFallos ─► RegistroFallos ─► AlmacenEventos (archivo JSON)
```

Ciclo de la cola con retención (cambia el paso por trabajo de la 028):

```
listarTrabajos ─► ¿hay Pendiente/Enviado? ── no ─► fin (disponibilidad sin cambios)
        │ sí
        ▼
impresora.abrir() ── ErrorImpresora ─► disponibilidad = NoDisponible(motivo); retenidos = N; fin
        │ ok
        ▼ por cada trabajo, en orden
  consultarPapel() ── SinPapel ─► disponibilidad = SinPapel; retenidos = restantes; fin
        │ ConPapel / Desconocido
        ▼
  reclamar (409/404 → saltar) ─► enviar(bytes) ── ErrorImpresora ─► informar impreso:false (Fallido, 028);
        │                                                         cerrar y volver a abrir antes del siguiente
        ▼
  informar impreso:true (3 reintentos del informe, 028)
fin: cerrar; disponibilidad = Lista; retenidos = 0
```

El backend, el contrato y la web no cambian (RNF-02).

## Componentes

**Módulo `nucleo`**

- **`ImpresoraPuerto`** (cambia): añade `suspend fun abrir(): ConexionImpresora`, que lanza `ErrorImpresora`
  (`NoConectada`, `NoEmparejada`, `PermisoDenegado`, `BluetoothApagado` nuevo). **`ConexionImpresora`**
  (`Closeable`): `suspend fun consultarPapel(): EstadoPapel`, `suspend fun enviar(bytes)` (lanza
  `ErrorImpresora.ErrorEnvio`) y `close()`. `imprimir(bytes)` se conserva como función de extensión sobre
  `abrir/enviar/close` para la prueba de impresión. Cubre: RF-08, RF-09, RF-11, RNF-04
- **`EstadoPapel`**: `ConPapel`, `SinPapel`, `Desconocido`; `EstadoPapel.desdeRespuesta(byte?)` interpreta la
  respuesta a `DLE EOT 4` (`10 04 04`): `null` o bits fijos incorrectos (`b and 0x93 != 0x12`) → `Desconocido`; bits 5
  y 6 activos (`b and 0x60 == 0x60`) → `SinPapel`; si no, `ConPapel`. «Papel por acabarse» (bits 2–3) se ignora.
  Cubre: RF-09
- **`DisponibilidadImpresora`**: `SinComprobar`, `Lista`, `NoDisponible(motivo)`, `SinPapel`; la publica el
  `ProcesadorCola` en un `StateFlow`. Cubre: RF-02, RF-08, RF-09, RF-12
- **`ProcesadorCola`** (cambia): el ciclo sigue el diagrama: sólo abre la impresora si hay trabajos `Pendiente` o
  `Enviado`; publica `retenidos: StateFlow<Int>` y `disponibilidad`; un fallo de `abrir()` o «sin papel» deja los
  trabajos sin reclamar; un `ErrorEnvio` informa `impreso:false` (028/RF-12) y obliga a reabrir y consultar antes del
  siguiente. `reintentar`/`reintentarTodos` siguen el mismo paso: con la impresora no disponible no reclaman y anotan
  el motivo. Añade `comprobarImpresora()` (abre, consulta papel, cierra; actualiza `disponibilidad`) que usa el mismo
  `turno` para no cruzarse con una impresión, y un `SharedFlow<String>` de fallos de envío para el registro.
  Cubre: RF-08, RF-09, RF-10, RF-11, RF-12
- **`ProgramadorComprobaciones`**: mientras está activo, si `retenidos > 0` pide un ciclo cada 10 s; si no, llama a
  `comprobarImpresora()` cada 60 s. Usa `delay`, así que en las pruebas corre con tiempo virtual. Cubre: RF-10, RF-12
- **`PoliticaAlarma`**: combina `retenidos`, el número de filas «Con fallo» y el estado de conexión con un `Reloj`
  inyectado; la conexión cuenta como problema cuando lleva más de 2 min sin «Conectado». Publica
  `StateFlow<EstadoAlarma>(activa: Boolean, sonando: Boolean, motivos: List<String>)` con los motivos «Impresora no
  disponible: N tickets retenidos», «Impresora sin papel: N tickets retenidos», «N tickets con fallo» y «Sin conexión
  con el servidor». `silenciar()` pone `sonando = false` durante 5 min manteniendo `activa`; al vencer, si sigue
  `activa`, vuelve a sonar; al dejar de estar activa se reinicia el silencio. La impresora no disponible sin trabajos
  no activa la alarma. Cubre: RF-13, RF-14, RF-15, RF-16
- **`RegistroFallos`** y puerto **`AlmacenEventos`** (`leer(): List<EventoFallo>`, `guardar(lista)`):
  `EventoFallo(instante, tipo, motivo)` con tipos `ImpresoraNoDisponible`, `SinPapel`, `ImpresoraLista`,
  `ErrorEnvio`, `ConexionPerdida`, `ConexionRestablecida`; conserva los últimos 200 (descarta los más viejos) y los
  expone del más reciente al más antiguo en un `StateFlow`. Los motivos son textos fijos de la app; nunca incluyen el
  código ni datos del ticket. Cubre: RF-17, RF-18, RF-19, RNF-03
- **`ObservadorFallos`**: escucha `disponibilidad` y el estado de conexión con `distinctUntilChanged` y los fallos de
  envío, y anota sólo los cambios (`SinComprobar` no se anota; `Reconectando…` → `Sin conexión` no se duplica).
  Cubre: RF-17
- **`TextoNotificacion`**: función pura que arma el título y el texto de la notificación fija desde conexión, nombre de
  la impresora Activa, disponibilidad y retenidos (p. ej. «Conectado · Impresora X: Lista» y «Impresora X: No
  disponible · 3 tickets retenidos»). Cubre: RF-02
- **`MotorImpresion`**: crea y arranca en un `CoroutineScope` propio el `Orquestador` (028), el
  `ProgramadorComprobaciones`, la `PoliticaAlarma` y el `ObservadorFallos`; `iniciar()` es idempotente;
  `detener()` cancela todo. Expone `activo: StateFlow<Boolean>`, que pasa a `false` cuando la vinculación se borra
  (desvincular o 401), y `debeArrancarAlEncender()` = hay vinculación guardada. Cubre: RF-01, RF-03, RF-04
- **`PoliticaPantalla`** (cambia): `MANTENER_ENCENDIDA_EN_PRINCIPAL = false`; la prueba `028/RF-22` se sustituye por
  `029/RF-07`. Cubre: RF-07

**Módulo `app` (Android)**

- **`ServicioImpresion`**: `Service` en primer plano con `foregroundServiceType="connectedDevice"`, `START_STICKY`.
  Al crearse llama a `motor.iniciar()`, toma un `PARTIAL_WAKE_LOCK` y un `WifiLock` mientras corre, publica la
  notificación fija (canal «Estado», importancia baja) con `TextoNotificacion` y la de alerta (canal «Alarma»,
  importancia alta) con la acción «Silenciar»; arranca y detiene `SonidoAlarma` según `EstadoAlarma.sonando`; se
  detiene solo (`stopSelf`) cuando `motor.activo` pasa a `false`, liberando los bloqueos y quitando las
  notificaciones. Cubre: RF-01, RF-02, RF-04, RF-13, RF-14, RF-15 (verificación manual)
- **`ReceptorArranque`**: `BroadcastReceiver` de `BOOT_COMPLETED` y `MY_PACKAGE_REPLACED`; si
  `motor.debeArrancarAlEncender()`, inicia `ServicioImpresion`. Cubre: RF-03 (verificación manual)
- **`SonidoAlarma`**: `MediaPlayer` en bucle con el tono de alarma por defecto (`RingtoneManager.TYPE_ALARM`, o el de
  notificación si no hay) y `AudioAttributes.USAGE_ALARM`, que suena aunque el teléfono esté en silencio. Cubre: RF-13,
  RF-15 (verificación manual)
- **`AlmacenEventosArchivo`**: implementa `AlmacenEventos` con un archivo JSON en el almacenamiento interno de la app
  (`filesDir/registro-fallos.json`). Cubre: RF-18
- **`ImpresoraBluetoothSpp`** (cambia): implementa `abrir()` (socket RFCOMM conectado; Bluetooth apagado →
  `BluetoothApagado`) y `ConexionImpresora`: `consultarPapel()` escribe `10 04 04` y lee un byte con espera máxima de 1
  s (sondeo de `available()`), `enviar(bytes)` escribe los bytes del ticket tal cual. Cubre: RF-08, RF-09, RF-11,
  RNF-04 (verificación manual)
- **Interfaz (Compose)**: la pantalla principal quita `FLAG_KEEP_SCREEN_ON`, inicia el servicio al abrir con
  vinculación, muestra el aviso de batería con su botón (`ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS`), pide
  `POST_NOTIFICATIONS` en API 33+ y muestra su aviso, muestra los tickets retenidos y el aviso de alarma con
  «Silenciar», y enlaza a la nueva pantalla **«Registro»** (lista del más reciente al más antiguo). Al terminar de
  vincular se abre una vez la solicitud de exclusión de batería. Cubre: RF-05, RF-06, RF-07, RF-13, RF-19 (verificación
  manual)
- **Manifiesto**: permisos `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_CONNECTED_DEVICE`, `RECEIVE_BOOT_COMPLETED`,
  `POST_NOTIFICATIONS`, `REQUEST_IGNORE_BATTERY_OPTIMIZATIONS` y `WAKE_LOCK`; el servicio y el receptor. Cubre: RF-01,
  RF-03, RNF-02

**Documentación (Art. 5, RNF-05):** `apps/android/README.md` con el funcionamiento en segundo plano, la exclusión de
batería, la alarma, el registro y la lista de verificación manual nueva; `docs/context/glossary.md` con «servicio de
impresión», «ticket retenido», «alarma de impresión» y «registro de fallos»; `docs/context/architecture-map.md` con el
servicio y el motor.

## Datos

- **En el teléfono:** la vinculación y la impresora Activa (028, cifradas) y el registro de fallos en
  `filesDir/registro-fallos.json`: lista de hasta 200 `{ instante (ISO-8601), tipo, motivo }`. El registro no es
  secreto ni personal, por eso no se cifra; sí queda en el almacenamiento privado de la app. Se conserva al desvincular.
- **En memoria:** retenidos, disponibilidad de la impresora, estado de la alarma y fin del silencio. Al reiniciar se
  recalculan en el primer ciclo.
- **Servidor:** sin cambios. Los trabajos retenidos son trabajos `Pendiente` (o `Enviado` con reclamo vencido) que la
  app aún no reclamó.

## Manejo de errores

- **Impresora no disponible al abrir** (apagada, fuera de alcance, Bluetooth apagado, no emparejada, sin permiso): no
  se reclama nada, se cuentan los retenidos, se anota el cambio y se reintenta cada 10 s. Nada pasa a `Fallido`.
- **Sin papel:** igual que no disponible, a partir del trabajo en que se detectó.
- **La impresora no contesta `DLE EOT` o contesta algo que no se entiende:** se imprime igual (`Desconocido`).
- **Fallo durante el envío ya reclamado:** `impreso:false`, fila en «Con fallo» y reintento manual (028); se cierra la
  conexión y se comprueba de nuevo antes del siguiente trabajo, que, si la impresora ya no responde, queda retenido.
- **Sin conexión con el servidor:** la reconexión es la de la 028; a los 2 minutos sin «Conectado» suena la alarma.
- **401:** como en la 028 se borra la vinculación; además el motor queda inactivo, el servicio se detiene y la alarma
  se apaga.
- **Android mata el servicio:** `START_STICKY` lo recrea y el primer ciclo recalcula todo. Sin exclusión de batería,
  Android puede pausarlo: por eso el aviso permanente (RF-05).
- **Teléfono con bloqueo de pantalla:** `BOOT_COMPLETED` llega después del primer desbloqueo; se documenta en el
  README.
- **«No molestar» configurado para silenciar alarmas:** la alerta visual sigue; se documenta.
- **Archivo del registro dañado o ilegible:** se empieza un registro vacío sin detener el servicio.
- **Logs:** nunca incluyen el código de vinculación, la URL con credenciales ni datos de clientes (RNF-03).

## Estrategia de pruebas

Pruebas del módulo `nucleo` con JUnit 5, `kotlinx-coroutines-test` (tiempo virtual), `MockWebServer`, una
`ImpresoraPuerto` falsa que puede fallar al abrir, contestar «sin papel», no contestar o fallar al enviar, y almacenes
en memoria. Se ejecutan con `./gradlew :nucleo:test` (RNF-01). Las pruebas de la 028 siguen pasando salvo `028/RF-22`,
que se reemplaza por `029/RF-07`.

- **Motor:**
  - `029/RF-01: con vinculación el motor arranca el hub y el ciclo, y iniciar dos veces no duplica nada`
  - `029/RF-02: el texto de la notificación muestra conexión, impresora, disponibilidad y retenidos`
  - `029/RF-03: debe arrancar al encender sólo si hay vinculación guardada`
  - `029/RF-04: desvincular o un 401 dejan el motor inactivo y apagan la alarma`
  - `029/RF-07: la pantalla principal ya no pide mantener la pantalla encendida`
- **Retención:**
  - `029/RF-08: si la impresora no abre no reclama ningún trabajo y los cuenta como retenidos`
  - `029/RF-09: sin papel no reclama ese ni los siguientes; sin respuesta imprime igual`
  - `029/RF-09: interpreta la respuesta de DLE EOT 4 (con papel, sin papel, bits fijos incorrectos, nula)`
  - `029/RF-10: con retenidos repite el ciclo cada 10 s y al volver la impresora imprime en orden una sola vez`
  - `029/RF-11: un fallo de envío informa impreso false y vuelve a comprobar la impresora antes del siguiente`
  - `029/RF-12: sin trabajos comprueba la impresora cada 60 s sin reclamar ni activar la alarma`
- **Alarma:**
  - `029/RF-13: suena con retenidos, con trabajos con fallo y tras 2 min sin conexión, pero no antes`
  - `029/RF-14: deja de sonar cuando se resuelven todas las situaciones`
  - `029/RF-15: silenciar calla 5 min, mantiene la alerta y vuelve a sonar si sigue el problema`
  - `029/RF-16: la impresora no disponible sin trabajos ni fallos no hace sonar la alarma`
- **Registro:**
  - `029/RF-17: anota sólo los cambios de impresora y de conexión y cada fallo de envío`
  - `029/RF-18: conserva los últimos 200 eventos y los relee del almacén sin código ni datos del ticket`
  - `029/RF-19: lista los eventos del más reciente al más antiguo`
- **Lo que no se prueba en JVM:** el servicio en primer plano, el arranque al encender, el sonido, las
  notificaciones, la exclusión de batería, el permiso de notificaciones, la consulta real `DLE EOT` y las pantallas.
  Se verifican con la lista manual de `apps/android/README.md` (incluye las pruebas clave del backlog: apagar el wifi
  y entrar 3 pedidos, quitar el papel, apagar la impresora y dejar la app 30 minutos en segundo plano) y con el
  compilado `:app:assembleDebug`.
