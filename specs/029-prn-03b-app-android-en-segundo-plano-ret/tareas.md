---
feature: 029-prn-03b-app-android-en-segundo-plano-ret
estado: borrador
---
# Tareas: PRN-03b: app Android en segundo plano, retención y alertas

> **Para quien ejecute:** usa `superpowers:subagent-driven-development` (lo decide `/implementar`). Los pasos usan
> casillas `- [ ]`.

**Objetivo:** que la app de impresión de la 028 siga imprimiendo desde un servicio en primer plano (también tras
reiniciar el teléfono), retenga los tickets cuando la impresora no está disponible, avise con una alarma y guarde un
registro local de fallos.

**Arquitectura:** la lógica nueva vive en `apps/android/nucleo` (Kotlin/JVM puro, probada con `./gradlew :nucleo:test`
y tiempo virtual de coroutines): conexión con la impresora y papel, retención en `ProcesadorCola`, programador de
comprobaciones, política de alarma, registro de fallos y `MotorImpresion`, que une todo. `apps/android/app` aporta el
servicio en primer plano, el arranque al encender, el sonido, las notificaciones, el archivo del registro y las
pantallas.

**Stack:** el de la 028 (Kotlin 2.0.21, JVM 17, kotlinx.coroutines 1.9.0 + `kotlinx-coroutines-test`,
kotlinx.serialization-json 1.7.3, OkHttp 4.12.0, SignalR Java 8.0.10, JUnit 5.11.3, AGP 8.7.3, Compose BOM
2024.10.01). Sin dependencias nuevas.

**Spec:** `specs/029-prn-03b-app-android-en-segundo-plano-ret/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Paquete base `com.restaurante.impresion`; `nucleo` no importa nada de `android.*` ni `androidx.*`.
- Tests JUnit 5 con `@DisplayName("029/RF-NN: ...")`; dobles escritos a mano en
  `nucleo/src/test/kotlin/com/restaurante/impresion/dobles/`. Las pruebas de la 028 deben seguir pasando; la única que
  se sustituye es `028/RF-22` (por `029/RF-07`).
- El tiempo (10 s, 60 s, 2 min, 5 min) se mide con `delay` en el `CoroutineScope` inyectado; las pruebas usan
  `runTest`/`TestScope` y `advanceTimeBy`. Los instantes del registro salen de un `java.time.Clock` inyectado.
- Valores fijos: reintento con retenidos **10 000 ms**; comprobación sin trabajos **60 000 ms**; umbral sin conexión
  **120 000 ms**; silencio **300 000 ms**; consulta de papel `byteArrayOf(0x10, 0x04, 0x04)` con espera máxima
  **1 000 ms**; registro de **200** eventos.
- Textos exactos (mismo texto en notificación, pantalla y registro):
  - Disponibilidad: «Lista», «No disponible», «Sin papel», «Sin comprobar».
  - Retenidos: «1 ticket retenido» / «N tickets retenidos». Fallos: «1 ticket con fallo» / «N tickets con fallo».
  - Motivos de alarma: «Impresora no disponible: {retenidos}», «Impresora sin papel: {retenidos}», «{fallos}»,
    «Sin conexión con el servidor».
  - Notificación fija: título «Impresión · {Conectado | Reconectando… | Sin conexión}»; texto «{nombre}:
    {disponibilidad}» más « · {retenidos}» si hay; sin impresora Activa, «Sin impresora Activa».
  - Motivos del registro: los de `ErrorImpresora` («Impresora no conectada», «Impresora no emparejada», «Permiso de
    Bluetooth denegado», «Bluetooth apagado», «Error al enviar a la impresora»), «Impresora sin papel», «Impresora
    lista», «Conexión con el servidor perdida», «Conexión con el servidor restablecida».
  - Avisos de RF-05 y RF-06: los del requerimiento, literales.
- Nunca se escriben en registros, notificación ni archivo el código de vinculación, los bytes del ticket ni datos de
  clientes (RNF-03). Los bytes del ticket van a la impresora tal cual; la consulta de papel va por la misma conexión
  pero en su propia escritura, nunca concatenada al ticket (RNF-04).
- Servicio: `foregroundServiceType="connectedDevice"`; `minSdk` 26, `targetSdk` 35. Sin cambios en `apps/api` ni
  `apps/web`.
- Comandos: `cd apps/android && ./gradlew :nucleo:test` (pruebas); `:app:assembleDebug` necesita el SDK de Android
  (`ANDROID_HOME`).

## Enfoque de revisión

Casos que el spec implica sin nombrarlos; cada uno tiene su prueba en la tarea indicada:

1. La impresora se cae a mitad de un ciclo tras imprimir 2 de 4 tickets: el que falló queda `Fallido`, el siguiente
   no abre y los 2 restantes quedan retenidos, no `Fallido`. (T-02)
2. «Reintentar» manual con la impresora apagada: no reclama, el trabajo sigue en «Con fallo» con motivo «Impresora no
   conectada» y no se informa nada al servidor. (T-02)
3. El hub arranca en «Reconectando…»: la alarma no suena en los primeros 2 minutos tras abrir la app ni tras una
   desconexión breve que se recupera a los 90 s. (T-04)
4. `MotorImpresion.iniciar()` dos veces (Android recrea el servicio y la pantalla también lo pide): un solo hub, un
   solo programador. (T-06)
5. El almacén del registro lanza al leer (archivo dañado): el registro empieza vacío y sigue anotando. (T-05)

---

### T-01 [RF-09]: Conexión con la impresora y consulta del papel
Archivos:
- Modificar: `apps/android/nucleo/src/main/kotlin/com/restaurante/impresion/ImpresoraPuerto.kt`,
  `ServicioImpresoras.kt`
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{ConexionImpresora.kt, EstadoPapel.kt}`
- Modificar: `nucleo/src/test/kotlin/com/restaurante/impresion/dobles/ImpresoraFalsa.kt`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/EstadoPapelTest.kt`

Interfaces:
- Produce: `interface ImpresoraPuerto { suspend fun abrir(): ConexionImpresora; fun listarEmparejadas(): List<ImpresoraEmparejada>; suspend fun imprimir(bytes: ByteArray) /* default: abrir().use { it.enviar(bytes) } */ }`.
- Produce: `interface ConexionImpresora : java.io.Closeable { suspend fun consultarPapel(): EstadoPapel; suspend fun enviar(bytes: ByteArray) }`.
- Produce: `enum class EstadoPapel { ConPapel, SinPapel, Desconocido; companion object { fun desdeRespuesta(b: Byte?): EstadoPapel; val CONSULTA: ByteArray /* 10 04 04 */ } }`.
- Produce: `ErrorImpresora.BluetoothApagado` («Bluetooth apagado»); `ServicioImpresoras.mensajePara` lo trata como los
  de «Enciende la impresora y el Bluetooth».
- Produce en `ImpresoraFalsa`: `var fallaAlAbrir: ErrorImpresora?` (lanzado en `abrir()`), `var papel: EstadoPapel =
  Desconocido`, `var aperturas: Int`, `var consultas: Int`; el `falla` existente se lanza en `enviar` (así las pruebas
  de la 028 no cambian); `bitacora` anota `"abrir"`, `"papel"`, `"imprimir"`, `"cerrar"`.

Pasos TDD:
- [ ] Test rojo `029/RF-09: interpreta la respuesta de DLE EOT 4 (con papel, sin papel, bits fijos incorrectos, nula)`:
  `desdeRespuesta(0x12)` = `ConPapel`; `0x72` = `SinPapel`; `0x1E` (papel por acabarse) = `ConPapel`; `0x00` y `0xFF`
  = `Desconocido`; `null` = `Desconocido`; `CONSULTA` = `[0x10, 0x04, 0x04]`.
- [ ] Implementar `EstadoPapel` (`(b and 0x93) != 0x12` → `Desconocido`; `(b and 0x60) == 0x60` → `SinPapel`),
  `ConexionImpresora`, `abrir()` con `imprimir` por defecto, `BluetoothApagado` y el doble.
- [ ] Verde: `./gradlew :nucleo:test` (todas, incluidas las de la 028).
- [ ] Commit `feat(029): conexión con la impresora y consulta del papel`.

### T-02 [RF-08, RF-09, RF-11]: Retener los trabajos cuando la impresora no está disponible
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/DisponibilidadImpresora.kt`
- Modificar: `nucleo/src/main/kotlin/com/restaurante/impresion/ProcesadorCola.kt`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/ProcesadorColaRetencionTest.kt`

Interfaces:
- Consume: `ImpresoraPuerto.abrir`, `ConexionImpresora`, `EstadoPapel` (T-01).
- Produce: `sealed interface DisponibilidadImpresora { SinComprobar; Lista; data class NoDisponible(val motivo: String); SinPapel }` (objetos `data object`), con `val texto: String` («Sin comprobar», «Lista», «No disponible», «Sin papel»).
- Produce en `ProcesadorCola`: `val disponibilidad: StateFlow<DisponibilidadImpresora>` (inicial `SinComprobar`),
  `val retenidos: StateFlow<Int>`, `val fallosEnvio: SharedFlow<String>` (motivo de cada `ErrorEnvio` u otro error al
  enviar; `extraBufferCapacity` suficiente para no suspender).

Comportamiento: el ciclo lista; si no hay `Pendiente`/`Enviado` termina sin abrir (deja `retenidos = 0`). Si hay,
abre una conexión por ciclo dentro del `turno`; `ErrorImpresora` al abrir → `NoDisponible(e.motivo)`, `retenidos =
N`, nada se reclama ni se informa. Por trabajo: `consultarPapel()`; `SinPapel` → `disponibilidad = SinPapel`,
`retenidos = restantes`, fin; si no, reclamar → `enviar` → informar (028). Error al enviar → `impreso:false` (028),
emite en `fallosEnvio`, cierra y vuelve a abrir antes del siguiente (si no abre, los restantes quedan retenidos). Al
terminar sin retenidos: `disponibilidad = Lista`, `retenidos = 0`. `reintentar`/`reintentarTodos` siguen el mismo
paso: si la impresora no abre o no tiene papel, no reclaman, actualizan `disponibilidad` y anotan el motivo en la fila
«Con fallo» sin informar al servidor.

Pasos TDD:
- [ ] Test rojo `029/RF-08: si la impresora no abre no reclama ningún trabajo y los cuenta como retenidos`: 3
  `Pendiente`, `fallaAlAbrir = NoConectada` → 0 reclamos en `ServidorImpresionFalso`, `retenidos = 3`,
  `disponibilidad = NoDisponible("Impresora no conectada")`, `fallos` vacía.
- [ ] Test rojo `029/RF-08: sin trabajos pendientes el ciclo no abre la impresora`: lista con sólo `Fallido` →
  `aperturas = 0`.
- [ ] Test rojo `029/RF-09: sin papel no reclama ese ni los siguientes; sin respuesta imprime igual`: con `papel =
  SinPapel` y 2 pendientes → 0 reclamos, `retenidos = 2`, `disponibilidad = SinPapel`; con `Desconocido` → los 2 se
  imprimen y `disponibilidad = Lista`; la bitácora muestra `"papel"` antes de cada reclamo y la consulta nunca forma
  parte de `impresiones`.
- [ ] Test rojo `029/RF-11: un fallo de envío informa impreso false y vuelve a comprobar la impresora antes del
  siguiente` (enfoque 1): 4 pendientes; los 2 primeros se imprimen; el 3.º falla al enviar (`ErrorEnvio`) y desde ahí
  `fallaAlAbrir = NoConectada` → el 3.º se informa `impreso:false` y queda en «Con fallo», `fallosEnvio` emite «Error al
  enviar a la impresora», el 4.º no se reclama, `retenidos = 1`.
- [ ] Test rojo `029/RF-08: reintentar con la impresora apagada no reclama ni informa` (enfoque 2).
- [ ] Implementar; verde con `./gradlew :nucleo:test`.
- [ ] Commit `feat(029): retener los trabajos si la impresora no está disponible`.

### T-03 [RF-10, RF-12]: Reintento cada 10 s y comprobación cada 60 s
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/ProgramadorComprobaciones.kt`
- Modificar: `nucleo/src/main/kotlin/com/restaurante/impresion/ProcesadorCola.kt` (`comprobarImpresora()`)
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/ProgramadorComprobacionesTest.kt`

Interfaces:
- Consume: `ProcesadorCola.retenidos`, `solicitarCiclo()`, `disponibilidad` (T-02).
- Produce: `suspend fun ProcesadorCola.comprobarImpresora()` — dentro del `turno`: sin Activa no hace nada; abre,
  consulta papel, cierra; actualiza `disponibilidad` (`Lista`, `SinPapel` o `NoDisponible(motivo)`; `Desconocido` →
  `Lista`). Nunca reclama ni informa.
- Produce: `class ProgramadorComprobaciones(procesador: ProcesadorCola) { fun iniciar(scope: CoroutineScope): Job }` —
  bucle: si `retenidos.value > 0`, `delay(10_000)` y `solicitarCiclo()`; si no, `delay(60_000)` y
  `comprobarImpresora()`; al pasar `retenidos` de 0 a >0 el siguiente reintento llega a los 10 s (no espera los 60 s
  pendientes). Errores no cancelan el bucle (se registran por clase).

Pasos TDD:
- [ ] Test rojo `029/RF-10: con retenidos repite el ciclo cada 10 s y al volver la impresora imprime en orden una sola
  vez`: 3 pendientes con `fallaAlAbrir`; ciclo inicial; `advanceTimeBy(9_999)` → 1 apertura; a 10 000 ms → 2; se quita
  la falla; a 20 000 ms los 3 se imprimen en el orden del servidor; a 60 000 ms siguen siendo 3 impresiones.
- [ ] Test rojo `029/RF-12: sin trabajos comprueba la impresora cada 60 s sin reclamar ni activar la alarma`: sin
  trabajos, `advanceTimeBy(60_000)` → 1 apertura, 0 reclamos, `disponibilidad = Lista`; con `fallaAlAbrir` a los
  120 000 ms → `NoDisponible`, `retenidos = 0`.
- [ ] Test rojo `029/RF-12: la comprobación no se cruza con una impresión en curso` (impresora con `compuerta`:
  `maximoSimultaneas = 1`).
- [ ] Implementar; verde; commit `feat(029): reintento de retenidos y comprobación periódica`.

### T-04 [RF-13, RF-14, RF-15, RF-16]: Política de alarma
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/PoliticaAlarma.kt`, `Textos.kt` (pluralización y textos
  fijos compartidos)
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/PoliticaAlarmaTest.kt`

Interfaces:
- Produce: `data class EstadoAlarma(val activa: Boolean, val sonando: Boolean, val motivos: List<String>)`.
- Produce: `class PoliticaAlarma(retenidos: StateFlow<Int>, disponibilidad: StateFlow<DisponibilidadImpresora>,
  fallos: StateFlow<List<FilaFallo>>, conexion: StateFlow<EstadoConexion>, scope: CoroutineScope) { val estado:
  StateFlow<EstadoAlarma>; fun silenciar(); fun detener() }`.
- Produce en `Textos.kt`: `fun ticketsRetenidos(n: Int): String`, `fun ticketsConFallo(n: Int): String`.

Reglas: motivos en este orden: retenidos > 0 → «Impresora sin papel: …» si `disponibilidad == SinPapel`, si no
«Impresora no disponible: …»; fallos > 0 → `ticketsConFallo`; conexión distinta de `Conectado` durante 120 000 ms
seguidos → «Sin conexión con el servidor» (el contador se reinicia al volver a `Conectado`). `activa = motivos no
vacíos`; `sonando = activa && !silenciado`. `silenciar()` silencia 300 000 ms; al vencer vuelve a sonar si sigue
activa; si deja de estar activa se cancela el silencio. `detener()` deja `EstadoAlarma(false, false, emptyList())` y
para de observar.

Pasos TDD:
- [ ] Test rojo `029/RF-13: suena con retenidos, con trabajos con fallo y tras 2 min sin conexión, pero no antes`:
  `retenidos = 2` → `sonando`, motivo «Impresora no disponible: 2 tickets retenidos»; 1 fallo → «1 ticket con fallo»;
  conexión `Reconectando` desde el inicio: a 119 999 ms no suena, a 120 000 ms suena con «Sin conexión con el
  servidor» (enfoque 3); desconexión que vuelve a `Conectado` a los 90 s no suena nunca.
- [ ] Test rojo `029/RF-14: deja de sonar cuando se resuelven todas las situaciones`.
- [ ] Test rojo `029/RF-15: silenciar calla 5 min, mantiene la alerta y vuelve a sonar si sigue el problema`:
  `silenciar()` → `activa = true`, `sonando = false`; a 299 999 ms sigue callada; a 300 000 ms suena.
- [ ] Test rojo `029/RF-16: la impresora no disponible sin trabajos ni fallos no hace sonar la alarma`.
- [ ] Implementar; verde; commit `feat(029): política de alarma`.

### T-05 [RF-17, RF-18, RF-19]: Registro de fallos
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{RegistroFallos.kt, AlmacenEventos.kt,
  ObservadorFallos.kt}`
- Crear: `nucleo/src/test/kotlin/com/restaurante/impresion/dobles/AlmacenEventosEnMemoria.kt`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/RegistroFallosTest.kt`

Interfaces:
- Produce: `enum class TipoEvento { ImpresoraNoDisponible, SinPapel, ImpresoraLista, ErrorEnvio, ConexionPerdida,
  ConexionRestablecida }`; `@Serializable data class EventoFallo(val instante: String /* ISO-8601 */, val tipo:
  TipoEvento, val motivo: String)`.
- Produce: `interface AlmacenEventos { fun leer(): List<EventoFallo>; fun guardar(eventos: List<EventoFallo>) }`.
- Produce: `class RegistroFallos(almacen: AlmacenEventos, reloj: java.time.Clock, registro: Registro) { val eventos:
  StateFlow<List<EventoFallo>> /* más reciente primero */; fun anotar(tipo: TipoEvento, motivo: String) }` — guarda
  tras cada anotación; conserva 200; si `leer()` lanza, empieza vacío y lo registra por clase.
- Produce: `class ObservadorFallos(disponibilidad: StateFlow<DisponibilidadImpresora>, conexion:
  StateFlow<EstadoConexion>, fallosEnvio: SharedFlow<String>, registro: RegistroFallos) { fun iniciar(scope:
  CoroutineScope): Job }` — `NoDisponible(m)` → `ImpresoraNoDisponible`/`m`; `SinPapel` → «Impresora sin papel»;
  `Lista` tras otro estado distinto de `SinComprobar` → «Impresora lista»; `SinComprobar` no se anota; conexión: de
  `Conectado` a otro → `ConexionPerdida`; de otro a `Conectado` sólo si antes hubo pérdida → `ConexionRestablecida`;
  `Reconectando`↔`SinConexion` no anota; cada `fallosEnvio` → `ErrorEnvio`.

Pasos TDD:
- [ ] Test rojo `029/RF-17: anota sólo los cambios de impresora y de conexión y cada fallo de envío`: la secuencia
  `SinComprobar, NoDisponible, NoDisponible, NoDisponible, Lista` produce 2 eventos; `Conectado, Reconectando,
  SinConexion, Reconectando, Conectado` produce 2; dos fallos de envío producen 2.
- [ ] Test rojo `029/RF-18: conserva los últimos 200 eventos y los relee del almacén sin código ni datos del ticket`:
  205 anotaciones → 200 guardadas, la más vieja es la n.º 6; un `RegistroFallos` nuevo sobre el mismo almacén ve los
  200; ningún evento contiene el código de la vinculación de prueba; almacén que lanza al leer → vacío y sigue
  anotando (enfoque 5).
- [ ] Test rojo `029/RF-19: lista los eventos del más reciente al más antiguo` (con `Clock` fijo que avanza).
- [ ] Implementar; verde; commit `feat(029): registro local de fallos`.

### T-06 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-06, RF-07]: Motor de impresión, textos de notificación y avisos, y pantalla
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{MotorImpresion.kt, TextoNotificacion.kt,
  AvisosSistema.kt}`
- Modificar: `PoliticaPantalla.kt` (`false`), `EstadoApp.kt` (añade `retenidos`, `disponibilidad`, `alarma` a
  `EstadoPantalla` y `silenciar()`)
- Modificar: `nucleo/src/test/kotlin/com/restaurante/impresion/EstadoAppTest.kt` (sustituye `028/RF-22`)
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/{MotorImpresionTest.kt, TextoNotificacionTest.kt,
  AvisosSistemaTest.kt}`

Interfaces:
- Consume: `Orquestador` (028), `ProgramadorComprobaciones` (T-03), `PoliticaAlarma` (T-04), `ObservadorFallos`/
  `RegistroFallos` (T-05).
- Produce: `class MotorImpresion(sesion: SesionVinculacion, cliente: ClienteTiempoReal, procesador: ProcesadorCola,
  registroFallos: RegistroFallos, scopePadre: CoroutineScope) { val activo: StateFlow<Boolean>; val alarma:
  StateFlow<EstadoAlarma>; fun iniciar(); fun silenciar(); fun debeArrancarAlEncender(): Boolean }` — `iniciar()` es
  idempotente y crea un scope hijo con el `Orquestador`, el `ProgramadorComprobaciones`, la `PoliticaAlarma` y el
  `ObservadorFallos`; cuando `sesion.actual` pasa a `null` (desvincular o 401) cancela ese scope, detiene el hub y la
  alarma y pone `activo = false`; un `iniciar()` posterior con vinculación vuelve a arrancar.
  `debeArrancarAlEncender() = sesion.actual.value != null`.
- Produce: `data class TextoNotificacion(val titulo: String, val texto: String) { companion object { fun de(conexion:
  EstadoConexion, impresora: String?, disponibilidad: DisponibilidadImpresora, retenidos: Int): TextoNotificacion } }`.
- Produce: `object AvisosSistema { const val BATERIA: String; const val NOTIFICACIONES: String; fun avisos(excluidaDeBateria:
  Boolean, requierePermisoNotificaciones: Boolean, tienePermisoNotificaciones: Boolean): List<String> }` con los textos
  literales de RF-05 y RF-06; la interfaz (T-08) muestra esta lista.
- Produce en `EstadoApp`: parámetro nuevo `alarma: StateFlow<EstadoAlarma>` (por defecto inactiva, para no romper las
  pruebas de la 028) y `fun silenciar()` delegado al motor.

Pasos TDD:
- [ ] Test rojo `029/RF-01: con vinculación el motor arranca el hub y el ciclo, y iniciar dos veces no duplica nada`
  (enfoque 4): `ConexionHubFalsa` ve 1 arranque; un `NuevoPedidoGuardado` produce 1 ciclo; `activo = true`.
- [ ] Test rojo `029/RF-02: el texto de la notificación muestra conexión, impresora, disponibilidad y retenidos`:
  `(Conectado, "Termica 58", Lista, 0)` → `("Impresión · Conectado", "Termica 58: Lista")`; `(Reconectando, "Termica
  58", NoDisponible("Impresora no conectada"), 3)` → `("Impresión · Reconectando…", "Termica 58: No disponible · 3
  tickets retenidos")`; `(SinConexion, null, SinComprobar, 0)` → texto «Sin impresora Activa»; `retenidos = 1` →
  «1 ticket retenido».
- [ ] Test rojo `029/RF-03: debe arrancar al encender sólo si hay vinculación guardada`.
- [ ] Test rojo `029/RF-04: desvincular o un 401 dejan el motor inactivo y apagan la alarma`: con alarma sonando,
  `desvincular()` → `activo = false`, `alarma.sonando = false`, el hub detenido; lo mismo con un 401 en `listarTrabajos`.
- [ ] Test rojo `029/RF-05: sin exclusión de batería se muestra el aviso de batería`: `avisos(false, false, false)`
  contiene `BATERIA` = «Android puede pausar la impresión: excluye la app de la optimización de batería»;
  `avisos(true, false, false)` vacía.
- [ ] Test rojo `029/RF-06: en Android 13+ sin permiso de notificaciones se muestra su aviso`: `avisos(true, true,
  false)` = `[NOTIFICACIONES]` («Sin permiso de notificaciones no verás el estado ni la alarma fuera de la app»);
  `avisos(true, true, true)` y `avisos(true, false, false)` vacías.
- [ ] Test rojo `029/RF-07: la pantalla principal ya no pide mantener la pantalla encendida` (reemplaza el de
  `028/RF-22` en `EstadoAppTest`).
- [ ] Implementar; verde con `./gradlew :nucleo:test`; commit `feat(029): motor de impresión y texto de la notificación`.

### T-07 [RF-01, RF-02, RF-03, RF-04, RF-08, RF-09, RF-13, RF-14, RF-15, RF-18]: Servicio en primer plano, arranque, sonido y adaptadores Android
Archivos:
- Crear: `apps/android/app/src/main/kotlin/com/restaurante/impresion/app/{ServicioImpresion.kt, ReceptorArranque.kt,
  SonidoAlarma.kt, AlmacenEventosArchivo.kt}`
- Modificar: `app/src/main/kotlin/com/restaurante/impresion/app/{ImpresoraBluetoothSpp.kt, AppImpresion.kt}`,
  `app/src/main/AndroidManifest.xml`

Interfaces:
- Consume: `MotorImpresion`, `TextoNotificacion`, `EstadoAlarma` (T-04, T-06), `AlmacenEventos` (T-05),
  `ImpresoraPuerto.abrir`/`ConexionImpresora` (T-01).
- Produce: `AppImpresion.motor: MotorImpresion` y `AppImpresion.registroFallos: RegistroFallos` (el `Orquestador` ya no
  se inicia en `onCreate`; lo arranca el motor); `ServicioImpresion.iniciar(contexto: Context)` (estático,
  `ContextCompat.startForegroundService`) y la acción `ACCION_SILENCIAR`.

Detalle: `ServicioImpresion` llama a `startForeground` con tipo `FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE` en API
29+ antes de cualquier otra cosa; canales «Estado» (`IMPORTANCE_LOW`, notificación `ongoing` con `TextoNotificacion`
y `PendingIntent` a `MainActivity`) y «Alarma» (`IMPORTANCE_HIGH`, motivos y acción «Silenciar»); `PARTIAL_WAKE_LOCK`
y `WifiLock` mientras corre; `SonidoAlarma.iniciar()/detener()` según `alarma.sonando`; `stopSelf()` y liberación de
bloqueos cuando `motor.activo` es `false`; `START_STICKY`. `ReceptorArranque` atiende `BOOT_COMPLETED` y
`MY_PACKAGE_REPLACED` y sólo inicia el servicio si `motor.debeArrancarAlEncender()`. `SonidoAlarma`: `MediaPlayer` con
`AudioAttributes.USAGE_ALARM`, `isLooping = true`, tono `RingtoneManager.TYPE_ALARM` (si es nulo,
`TYPE_NOTIFICATION`). `AlmacenEventosArchivo`: JSON en `filesDir/registro-fallos.json` con escritura atómica (archivo
temporal + renombrar); si no se puede leer devuelve lista vacía. `ImpresoraBluetoothSpp.abrir()`: las comprobaciones
actuales (Bluetooth apagado → `BluetoothApagado`, no emparejada, permiso) y `socket.connect()`; su
`ConexionImpresora.consultarPapel()` escribe `EstadoPapel.CONSULTA`, sondea `available()` hasta 1 000 ms y lee un byte
(`null` si no llega); `enviar` escribe y hace `flush` (la pausa de la 028 antes de cerrar pasa a `close()`). Manifiesto:
permisos `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_CONNECTED_DEVICE`, `RECEIVE_BOOT_COMPLETED`, `POST_NOTIFICATIONS`,
`REQUEST_IGNORE_BATTERY_OPTIMIZATIONS`, `WAKE_LOCK`, `ACCESS_WIFI_STATE`; `<service android:exported="false"
android:foregroundServiceType="connectedDevice">` y `<receiver android:exported="true">` con los dos filtros.

Pasos TDD:
- [ ] Sin pruebas JVM nuevas (código Android); la lógica ya está probada en T-01..T-06. Verificar que
  `./gradlew :nucleo:test` sigue verde.
- [ ] Compilar `./gradlew :app:assembleDebug` con `ANDROID_HOME` apuntando al SDK; debe terminar con
  `BUILD SUCCESSFUL`.
- [ ] Commit `feat(029): servicio en primer plano, arranque al encender y alarma`.

### T-08 [RF-05, RF-06, RF-07, RF-13, RF-15, RF-19]: Pantallas y documentación
Archivos:
- Modificar: `app/src/main/kotlin/com/restaurante/impresion/app/ui/{Principal.kt, Navegacion.kt, Vincular.kt}`,
  `MainActivity.kt`
- Crear: `app/src/main/kotlin/com/restaurante/impresion/app/ui/Registro.kt`
- Modificar: `apps/android/README.md`, `docs/context/glossary.md`, `docs/context/architecture-map.md`

Detalle: `Principal` quita `MantenerPantallaEncendida`/`FLAG_KEEP_SCREEN_ON`, llama a `ServicioImpresion.iniciar` al
abrir con vinculación, muestra `AvisosSistema.avisos(...)` (T-06) con
`PowerManager.isIgnoringBatteryOptimizations(packageName)`, `SDK_INT >= 33` y el permiso `POST_NOTIFICATIONS`; el
aviso de batería lleva un botón que abre `ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS`; pide `POST_NOTIFICATIONS` en
API 33+; muestra la disponibilidad y los retenidos, el aviso de alarma con sus motivos y «Silenciar» (`motor.silenciar()`)
y un botón «Registro». `Vincular` abre la solicitud de exclusión de batería una vez tras vincular con éxito.
`Registro` lista `registroFallos.eventos` (fecha y hora locales `dd/MM HH:mm:ss`, motivo). README: cómo funciona en
segundo plano, exclusión de batería, alarma y «No molestar», teléfono con PIN tras reiniciar, registro, y lista de
verificación manual nueva (apagar el wifi y entrar 3 pedidos → 3 pedidos impresos una vez, 2 tickets cada uno; quitar
el papel → alarma y retenidos; apagar la impresora con pedidos → retenidos y alarma, encenderla → salen solos;
«Silenciar» 5 min; reiniciar el teléfono → vuelve a imprimir; 30 min en segundo plano con la pantalla apagada → sigue
imprimiendo; desvincular → desaparece la notificación). Glosario: «servicio de impresión», «ticket retenido», «alarma
de impresión», «registro de fallos». Mapa de arquitectura: servicio y motor.

Pasos TDD:
- [ ] Sin pruebas JVM nuevas (interfaz Android); `./gradlew :nucleo:test` verde.
- [ ] `./gradlew :app:assembleDebug` con `BUILD SUCCESSFUL`.
- [ ] Commit `feat(029): avisos, alarma y registro en la interfaz; documentación`.
