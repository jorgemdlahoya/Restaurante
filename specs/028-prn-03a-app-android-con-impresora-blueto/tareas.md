---
feature: 028-prn-03a-app-android-con-impresora-blueto
estado: borrador
---
# Tareas: PRN-03a: app Android con impresora Bluetooth e impresión

> **Para quien ejecute:** usa `superpowers:subagent-driven-development` (lo decide `/implementar`). Los pasos usan
> casillas `- [ ]`.

**Objetivo:** la app Android de la sucursal: se vincula con el servidor, escucha los pedidos nuevos, reclama los
trabajos de impresión (021/022) y manda los tickets ESC/POS a la impresora Bluetooth.

**Arquitectura:** `apps/android/` con dos módulos Gradle. `nucleo` (Kotlin/JVM puro) contiene toda la lógica detrás de
puertos inyectables; `app` (Android) aporta la interfaz Compose, el Bluetooth SPP real y el almacén cifrado. Todas las
pruebas automáticas viven en `nucleo` y corren en la JVM.

**Stack:** Kotlin 2.0.21, JVM 17, Gradle (Kotlin DSL, wrapper), kotlinx.coroutines 1.9.0, kotlinx.serialization-json
1.7.3, OkHttp 4.12.0 (+ `mockwebserver`), `com.microsoft.signalr:signalr` 8.0.10, JUnit 5.11.3, AGP 8.7.3, Jetpack
Compose (BOM 2024.10.01), `androidx.security:security-crypto` 1.1.0-alpha06.

**Spec:** `specs/028-prn-03a-app-android-con-impresora-blueto/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Paquete base: `com.restaurante.impresion`; el módulo `nucleo` no importa nada de `android.*` ni de `androidx.*`.
- Los tests se nombran con `@DisplayName("028/RF-NN: ...")` (JUnit 5), porque la JVM no admite `/` en nombres de
  método; el nombre del método es libre. Una prueba de RNF lleva `028/RNF-NN` en el `@DisplayName`.
- Bluetooth, almacenes, reloj/espera y cliente de tiempo real son interfaces inyectadas (Art. 3); las pruebas usan
  dobles escritos a mano en `nucleo/src/test/kotlin/.../dobles/`, no mocks mágicos.
- Cabecera de autenticación: `X-Codigo-Dispositivo`. Rutas: `{servidor}/api/r/{restaurante}/s/{sucursal}/impresion/…`
  (`trabajos`, `trabajos/{id}/reclamo`, `trabajos/{id}/resultado`) y hub `…/impresion/tiempo-real`, evento
  `NuevoPedidoGuardado`.
- El código de vinculación y los bytes del ticket nunca se escriben en registros (Art. 1, RNF-01); los bytes del ticket
  se entregan a la impresora tal como llegan (RNF-02).
- Comando de pruebas del arnés (lo actualiza el usuario al aprobar): añadir `apps/android/` a `rutas_codigo` y
  `(cd apps/android && ./gradlew :nucleo:test)` a `comando_test`. `:nucleo:test` no necesita el SDK de Android, así que
  funciona en este contenedor; `:app:assembleDebug` exige el SDK y lo ejecuta el usuario en su máquina o en CI.
- Estados de la lista de trabajos del servidor: `Pendiente`, `Fallido` y `Enviado` (sólo con reclamo vencido).

## Enfoque de revisión

Casos que el spec implica y que las pruebas de cada tarea fijan (cada uno tiene su prueba en la tarea indicada):

1. Ticket con base64 inválido o vacío: se informa `impreso: false` («Ticket inválido»), no se manda nada. (T-04)
2. Aviso del hub mientras corre un ciclo: se hace una pasada más; lista vacía no falla. (T-05)
3. Campos de vinculación con espacios y barra final en la URL: se normalizan antes de guardar. (T-01)
4. 409 al informar el resultado («no está reclamado por este dispositivo»): se da por terminado sin reintentos. (T-04)
5. 401 durante un ciclo a medias: se corta el ciclo y no se imprime nada más. (T-02)

---

### T-01 [RF-01, RF-02]: Andamiaje Gradle, cliente del API y vinculación
Archivos:
- Crear: `apps/android/settings.gradle.kts`, `build.gradle.kts`, `gradle.properties`, `gradle/libs.versions.toml`,
  wrapper (`gradlew`, `gradle/wrapper/*`), `.gitignore` de `apps/android/`
- Crear: `apps/android/nucleo/build.gradle.kts` (plugin `kotlin("jvm")`, serialization, JUnit 5)
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{Vinculacion.kt, AlmacenVinculacion.kt,
  ClienteImpresionApi.kt, ErroresApi.kt, ServicioVinculacion.kt, TrabajoImpresion.kt}`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/ServicioVinculacionTest.kt`,
  `dobles/AlmacenVinculacionEnMemoria.kt`

Interfaces:
- Produce `data class Vinculacion(servidor: String, restaurante: String, sucursal: String, codigo: String)`;
  `interface AlmacenVinculacion { fun leer(): Vinculacion?; fun guardar(v: Vinculacion); fun borrar() }`.
- Produce `data class TrabajoImpresion(id: String, pedidoId: String, numeroOrden: String, estacion: String,
  estado: String, intentos: Int)` y `data class TrabajoReclamado(trabajo: TrabajoImpresion, ticket: ByteArray)`.
- Produce `sealed class ErrorApi : Exception` con `NoAutorizado`, `NoEncontrado`, `Conflicto(mensaje: String)`,
  `ErrorRed(causa: Throwable?)`.
- Produce `class ClienteImpresionApi(vinculacion: () -> Vinculacion?, http: OkHttpClient)` con
  `suspend fun listarTrabajos(): List<TrabajoImpresion>` (lanza `ErrorApi`).
- Produce `class ServicioVinculacion(api: (Vinculacion) -> ClienteImpresionApi, almacen: AlmacenVinculacion)` con
  `suspend fun vincular(datos: Vinculacion): ResultadoVinculacion`
  (`Exito` | `Rechazada(mensaje: String)`).

- [ ] **Paso 1: prueba roja** en `ServicioVinculacionTest` con `MockWebServer` y `AlmacenVinculacionEnMemoria`:
  - `@DisplayName("028/RF-01: vincula y guarda cuando el servidor responde 200")`: responde 200 `[]`; `vincular(...)`
    devuelve `Exito` y `almacen.leer()` es igual a los datos; la petición lleva `X-Codigo-Dispositivo` y la ruta
    `/api/r/la-esquina/s/centro/impresion/trabajos`.
  - `@DisplayName("028/RF-01: normaliza espacios y barra final antes de guardar")`: servidor `" http://host/ "` y
    código `" abc "` se guardan como `http://host` y `abc`.
  - `@DisplayName("028/RF-02: no guarda con datos vacíos, URL inválida, 401, 404 o sin red")`: cinco casos
    parametrizados; en cada uno `Rechazada` con mensaje no vacío y `almacen.leer()` sigue siendo `null`; los vacíos y
    la URL inválida no llegan a hacer petición.
- [ ] **Paso 2: ejecutar** `cd apps/android && ./gradlew :nucleo:test` → falla (clases no definidas).
- [ ] **Paso 3: implementar** el andamiaje Gradle (wrapper 8.14.3, `nucleo` JVM 17) y las clases de la lista.
  `vincular` valida (no vacíos tras `trim`, URL `http`/`https`, sin `/` final), llama a `listarTrabajos` y mapea
  `NoAutorizado`/`NoEncontrado`/`ErrorRed` a mensajes en español («Código no válido», «Sucursal no encontrada»,
  «Sin conexión con el servidor»). `ClienteImpresionApi` usa OkHttp con corrutinas, `kotlinx.serialization` con
  `ignoreUnknownKeys` y no registra el código.
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): andamiaje Gradle, cliente del API y vinculación (T-01)`.

### T-02 [RF-03, RF-04]: Desvincular, código fuera de los registros y 401
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{SesionVinculacion.kt, Registro.kt}`
- Modificar: `ClienteImpresionApi.kt`, `ServicioVinculacion.kt`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/SesionVinculacionTest.kt`

Interfaces:
- Consume: `AlmacenVinculacion`, `ClienteImpresionApi`, `ErrorApi.NoAutorizado` (T-01).
- Produce `class SesionVinculacion(almacen: AlmacenVinculacion)` con `val actual: StateFlow<Vinculacion?>`,
  `fun establecer(v: Vinculacion)`, `fun desvincular()` y `fun invalidarPorNoAutorizado()`; esta última borra el almacén,
  deja `actual` en `null` y emite en `val eventos: SharedFlow<EventoSesion>` el valor `Revincular`
  (texto «Esta impresora ya no está vinculada: vuelve a vincularla»).
- Produce `interface Registro { fun info(mensaje: String); fun error(mensaje: String, causa: Throwable? = null) }`
  y `class RegistroSeguro(destino: Registro, secretos: () -> List<String>) : Registro`, que sustituye cada secreto por
  `***` antes de reenviar.
- Modifica `ClienteImpresionApi` para recibir `sesion: SesionVinculacion` y, ante un 401, llamar
  `sesion.invalidarPorNoAutorizado()` antes de lanzar `NoAutorizado`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-03: desvincular borra la vinculación y detiene la sesión")`: tras `desvincular()`,
    `almacen.leer()` es `null` y `actual.value` es `null`.
  - `@DisplayName("028/RF-03: el código de vinculación no aparece en los registros")`: con `RegistroSeguro` y el
    código `SECRETO-43`, `info("GET con SECRETO-43")` llega al destino como `GET con ***`.
  - `@DisplayName("028/RF-04: un 401 limpia la vinculación y avisa que hay que vincular de nuevo")`: el servidor
    responde 401 a `listarTrabajos`; se lanza `NoAutorizado`, `almacen.leer()` es `null` y `eventos` emitió
    `Revincular`.
  - `@DisplayName("028/RF-04: un 401 a mitad de un ciclo corta las llamadas siguientes")`: tras el 401 una segunda
    llamada no hace petición (sin vinculación) y lanza `NoAutorizado`. (Caso 5 de Enfoque de revisión)
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** `SesionVinculacion`, `RegistroSeguro` y el ajuste de `ClienteImpresionApi`/
  `ServicioVinculacion` (usa la sesión en lugar de `AlmacenVinculacion` directo; `vincular` llama `establecer`).
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde (incluye T-01).
- [ ] **Paso 5: commit** `feat(028): sesión de vinculación, desvincular y 401 (T-02)`.

### T-03 [RF-10, RF-11]: Reclamar e imprimir el ticket tal cual
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{ImpresoraPuerto.kt, ProcesadorCola.kt}`
- Modificar: `ClienteImpresionApi.kt`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/ProcesadorColaTest.kt`, `dobles/ImpresoraFalsa.kt`,
  `dobles/ServidorImpresionFalso.kt` (envoltorio de `MockWebServer` con trabajos configurables)

Interfaces:
- Consume: `ClienteImpresionApi.listarTrabajos`, `TrabajoReclamado`, `ErrorApi` (T-01, T-02).
- Produce en `ClienteImpresionApi`: `suspend fun reclamar(id: String): TrabajoReclamado` (decodifica `ticket` base64
  estándar) y `suspend fun informarResultado(id: String, impreso: Boolean)`.
- Produce `interface ImpresoraPuerto { suspend fun imprimir(bytes: ByteArray); fun listarEmparejadas():
  List<ImpresoraEmparejada> }` con `data class ImpresoraEmparejada(nombre: String, direccion: String)` y
  `sealed class ErrorImpresora(val motivo: String) : Exception` con `NoConectada`, `NoEmparejada`, `PermisoDenegado`,
  `ErrorEnvio`.
- Produce `class ProcesadorCola(api: ClienteImpresionApi, impresora: ImpresoraPuerto, registro: Registro)` con
  `suspend fun ciclo()`: lista, procesa en orden y uno a uno los de estado `Pendiente` o `Enviado`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-10: reclama, imprime los bytes tal cual e informa impreso true, en orden y uno a uno")`:
    servidor con dos trabajos (Mostrador, Cocina) cuyos tickets en base64 decodifican a `[0x1B,0x40,…,0x1D,0x56,0x42,
    0x03]`; la `ImpresoraFalsa` recibe exactamente esos bytes, primero el más antiguo; el servidor recibió
    `resultado {"impreso":true}` por cada uno y la segunda impresión no empieza antes de informar la primera.
  - `@DisplayName("028/RF-10: procesa Pendiente y Enviado vencido, ignora Fallido")`: tres trabajos de los tres
    estados; se imprimen dos.
  - `@DisplayName("028/RF-11: un 409 o un 404 al reclamar se salta sin imprimir ni informar")`: el reclamo del primero
    responde 409 y el del segundo 404; no se imprime nada, no se informa nada y `ciclo()` termina sin lanzar.
  - `@DisplayName("028/RNF-02: el ticket del ejemplo documentado llega a la impresora sin cambios")`: lee el `ticket`
    base64 del bloque de respuesta de `docs/context/http/impresion.http` o, si no lo trae, el de una constante del
    test copiada de la 022; los bytes entregados son idénticos.
  - Lista vacía: `@DisplayName("028/RF-10: con la lista vacía no hace nada")`.
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** `reclamar`, `informarResultado`, `ImpresoraPuerto`, `ErrorImpresora` y el ciclo básico
  (el fallo de impresión y el reintento del informe son de T-04).
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): reclamar e imprimir el ticket tal cual (T-03)`.

### T-04 [RF-12, RF-13, RF-18]: Fallos de impresión y reintento del informe
Archivos:
- Modificar: `ProcesadorCola.kt`, `ClienteImpresionApi.kt`
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{Espera.kt, ResultadoTrabajo.kt}`
- Test: `ProcesadorColaFallosTest.kt`, `dobles/EsperaInmediata.kt`

Interfaces:
- Consume: `ProcesadorCola`, `ImpresoraFalsa`, `ServidorImpresionFalso` (T-03).
- Produce `fun interface Espera { suspend fun esperar(milisegundos: Long) }`; `ProcesadorCola` pasa a recibir
  `espera: Espera`.
- Produce `data class ResultadoTrabajo(trabajo: TrabajoImpresion, impreso: Boolean, motivo: String?, hora: Instant)` y
  `ProcesadorCola.resultados: SharedFlow<ResultadoTrabajo>`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-12: una impresión fallida informa impreso false con motivo y no se reintenta sola")`:
    `ImpresoraFalsa` lanza `NoConectada`; el servidor recibe `{"impreso":false}`, `resultados` emite
    `motivo = "Impresora no conectada"` y un segundo `ciclo()` con el trabajo ya `Fallido` no vuelve a intentarlo.
  - `@DisplayName("028/RF-12: un ticket con base64 inválido o vacío se informa como fallo sin imprimir")`: el reclamo
    trae `ticket: ""` o `"%%%"`; no se imprime, se informa `impreso:false` con motivo «Ticket inválido». (Caso 1)
  - `@DisplayName("028/RF-13: si falla el informe se reintenta sólo el informe, 3 veces, sin reimprimir")`: el
    resultado responde 500 las dos primeras veces y 200 la tercera; la impresora recibió un solo ticket, hubo 3
    peticiones de resultado y las esperas fueron `1000` y `2000`.
  - `@DisplayName("028/RF-13: si el informe no llega tras 3 intentos se avisa")`: `resultados` emite el trabajo con
    `motivo = "No se pudo informar el resultado"` y el ciclo sigue con el siguiente.
  - `@DisplayName("028/RF-13: un 409 al informar se da por terminado sin reintentos")`: una sola petición de resultado.
    (Caso 4)
  - `@DisplayName("028/RF-18: los trabajos Fallido no se reimprimen en el ciclo")`: lista con un `Fallido`; la
    impresora no recibe nada y no hay reclamo.
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** la captura de `ErrorImpresora` (y de base64 inválido) → `informarResultado(false)`; el
  reintento del informe con esperas de 1000 y 2000 ms; la emisión de `resultados`.
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): fallos de impresión y reintento del informe (T-04)`.

### T-05 [RF-14, RF-15]: Un solo ciclo a la vez y sin impresora Activa
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/AlmacenPreferencias.kt`
- Modificar: `ProcesadorCola.kt`
- Test: `ProcesadorColaConcurrenciaTest.kt`, `dobles/AlmacenPreferenciasEnMemoria.kt`

Interfaces:
- Produce `interface AlmacenPreferencias { fun leerActiva(): ImpresoraEmparejada?; fun guardarActiva(i:
  ImpresoraEmparejada) }`.
- Produce en `ProcesadorCola`: `fun solicitarCiclo()` (no suspende; encola) y `val aviso: StateFlow<String?>`;
  `ciclo()` pasa a ser privado. El constructor recibe `preferencias: AlmacenPreferencias` y un `CoroutineScope`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-14: dos avisos seguidos no solapan ciclos y se hace una pasada más")`: la
    `ImpresoraFalsa` se bloquea en el primer ticket; se llama `solicitarCiclo()` otra vez; al liberar, no hubo ningún
    instante con dos ciclos y se listó la cola dos veces. (Caso 2)
  - `@DisplayName("028/RF-14: un trabajo no se procesa dos veces a la vez")`: el mismo id en dos listas seguidas
    produce un solo reclamo.
  - `@DisplayName("028/RF-15: sin impresora Activa no reclama ningún trabajo y muestra el aviso")`: `aviso` es
    `Elige una impresora para imprimir` y no hay peticiones de reclamo.
  - `@DisplayName("028/RF-15: al elegir una impresora el aviso se limpia en el ciclo siguiente")`.
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** con un canal conflado (`Channel.CONFLATED`) y un único consumidor, más el conjunto de ids
  en curso; sin `Activa`, no se llama a `reclamar`.
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): ciclo único, repetición y aviso sin impresora (T-05)`.

### T-06 [RF-05, RF-06, RF-07, RF-08]: Impresoras emparejadas, Activa e imprimir prueba
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{ServicioImpresoras.kt, TicketPrueba.kt}`
- Test: `nucleo/src/test/kotlin/com/restaurante/impresion/ServicioImpresorasTest.kt`

Interfaces:
- Consume: `ImpresoraPuerto`, `ImpresoraEmparejada`, `ErrorImpresora`, `AlmacenPreferencias` (T-03, T-05).
- Produce `class ServicioImpresoras(impresora: ImpresoraPuerto, preferencias: AlmacenPreferencias)` con
  `fun emparejadas(): ResultadoLista` (`Lista(impresoras, activa)` | `NoDisponible(mensaje)`),
  `fun elegir(i: ImpresoraEmparejada)` y `suspend fun imprimirPrueba(): ResultadoPrueba`
  (`Impreso` | `Fallo(mensaje: String)`).
- Produce `object TicketPrueba { fun bytes(): ByteArray }`: `1B 40 1B 74 13`, líneas de texto en CP858 con «Ñ»,
  acentos y «¿Funciona?», terminado en `1D 56 42 03`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-05: lista las impresoras emparejadas con su nombre")`.
  - `@DisplayName("028/RF-06: la impresora Activa se guarda, se marca y se recupera")`: tras `elegir`, `emparejadas()`
    marca la elegida y un `ServicioImpresoras` nuevo sobre las mismas preferencias la recupera.
  - `@DisplayName("028/RF-07: imprimir prueba manda los bytes fijos y devuelve Impreso")`: la impresora recibe
    `TicketPrueba.bytes()`, que empieza por `1B 40 1B 74 13` y termina en `1D 56 42 03`, y contiene los bytes CP858 de
    «Ñ» (`A5`) y «á» (`A0`).
  - `@DisplayName("028/RF-07: si la prueba falla devuelve el motivo")`.
  - `@DisplayName("028/RF-08: sin Activa, sin Bluetooth o sin permiso devuelve el mensaje de qué hacer")`: tres casos
    (`sin Activa` → «Elige una impresora»; `PermisoDenegado` → «Concede el permiso de Bluetooth»;
    `NoConectada` → «Enciende la impresora y el Bluetooth»).
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** `ServicioImpresoras` y `TicketPrueba` (codificación con `Charset.forName("Cp858")`).
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): impresoras emparejadas, Activa y ticket de prueba (T-06)`.

### T-07 [RF-09, RF-16, RF-17]: Tiempo real, reconexión y arranque
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{ClienteTiempoReal.kt, PoliticaReconexion.kt,
  Orquestador.kt, EstadoConexion.kt}`
- Test: `ClienteTiempoRealTest.kt`, `OrquestadorTest.kt`, `dobles/ConexionHubFalsa.kt`

Interfaces:
- Consume: `ProcesadorCola.solicitarCiclo`, `SesionVinculacion`, `Espera`, `Registro`.
- Produce `enum class EstadoConexion { Conectado, Reconectando, SinConexion }`.
- Produce `interface ConexionHub { suspend fun conectar(); suspend fun cerrar(); fun alRecibirNuevoPedido(accion: ()
  -> Unit); fun alCerrarse(accion: (Throwable?) -> Unit) }` y su implementación `ConexionHubSignalR(vinculacion: ()
  -> Vinculacion)` con `com.microsoft.signalr` (cabecera `X-Codigo-Dispositivo`, evento `NuevoPedidoGuardado`).
- Produce `object PoliticaReconexion { val esperasMs = listOf(1000L, 2000L, 4000L, 8000L, 16000L, 30000L)
  fun espera(intento: Int): Long }` (a partir del 6.º intento, siempre 30000).
- Produce `class ClienteTiempoReal(conexion: ConexionHub, espera: Espera, registro: Registro)` con
  `val avisos: SharedFlow<Unit>`, `val estado: StateFlow<EstadoConexion>`, `fun iniciar(scope)` y `suspend fun
  detener()`.
- Produce `class Orquestador(sesion: SesionVinculacion, cliente: ClienteTiempoReal, procesador: ProcesadorCola)` con
  `fun iniciar(scope: CoroutineScope)`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-09: un NuevoPedidoGuardado dispara el ciclo de la cola")`: el hub falso emite el evento y el
    `ProcesadorCola` falso recibe `solicitarCiclo()`.
  - `@DisplayName("028/RF-16: procesa la cola al abrir y en cada conexión del hub")`: tras `iniciar` con vinculación
    hay un ciclo; al caerse y reconectarse el hub hay otro; sin vinculación no se conecta ni se pide ciclo.
  - `@DisplayName("028/RF-17: reconecta con espera 1, 2, 4, 8, 16 y 30 s y se detiene al desvincular")`: el hub falla
    siete veces; las esperas registradas son `1000, 2000, 4000, 8000, 16000, 30000, 30000`; tras `desvincular()` no hay
    más intentos; `estado` pasa por `Reconectando` y termina en `Conectado`.
  - `@DisplayName("028/RF-17: un 401 al conectar el hub invalida la vinculación y no reintenta")`.
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** `ClienteTiempoReal` con el bucle de reconexión, `ConexionHubSignalR` (negociación con la
  cabecera; sin prueba de red: la verificación real es manual) y `Orquestador`.
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): tiempo real, reconexión y arranque (T-07)`.

### T-08 [RF-19, RF-20, RF-21, RF-22]: Estado de la app y reintentos manuales
Archivos:
- Crear: `nucleo/src/main/kotlin/com/restaurante/impresion/{EstadoApp.kt, PoliticaPantalla.kt}`
- Modificar: `ProcesadorCola.kt`
- Test: `EstadoAppTest.kt`

Interfaces:
- Consume: `ProcesadorCola.resultados`, `ClienteTiempoReal.estado`, `ServicioImpresoras`, `ResultadoTrabajo`.
- Produce `data class FilaFallo(trabajo: TrabajoImpresion, motivo: String?)` y
  `data class EstadoPantalla(conexion: EstadoConexion, impresoraActiva: String?, aviso: String?, resultados:
  List<ResultadoTrabajo>, fallos: List<FilaFallo>)`.
- Produce `class EstadoApp(procesador, cliente, impresoras)` con `val estado: StateFlow<EstadoPantalla>` y
  `fun reintentar(id: String)` y `fun reintentarTodos()`, que delegan en `ProcesadorCola.reintentar(id)` y
  `ProcesadorCola.reintentarTodos()` (nuevos: reclaman, imprimen e informan como el ciclo, para trabajos `Fallido`).
- Produce `object PoliticaPantalla { const val MANTENER_ENCENDIDA_EN_PRINCIPAL = true }`.

- [ ] **Paso 1: prueba roja**:
  - `@DisplayName("028/RF-19: el estado expone conexión, impresora Activa y los últimos 20 resultados")`: tras 25
    resultados quedan los 20 más recientes, el más nuevo primero.
  - `@DisplayName("028/RF-20: «Con fallo» sale de los Fallido del servidor, con motivo si se conoce")`: dos `Fallido`,
    uno con motivo en la sesión y otro sin él (`motivo = null`); la lista se rehace en cada ciclo y al abrir.
  - `@DisplayName("028/RF-21: reintentar reclama, imprime e informa ese trabajo")`.
  - `@DisplayName("028/RF-21: reintentar todos procesa los Fallido en orden y deja en la lista los que vuelven a
    fallar con su nuevo motivo")`.
  - `@DisplayName("028/RF-22: la pantalla principal pide mantener la pantalla encendida")`:
    `PoliticaPantalla.MANTENER_ENCENDIDA_EN_PRINCIPAL` es verdadero.
- [ ] **Paso 2: ejecutar** `./gradlew :nucleo:test` → rojo.
- [ ] **Paso 3: implementar** `EstadoApp`, `reintentar`/`reintentarTodos` (reusan el paso por trabajo de T-03/T-04) y
  `PoliticaPantalla`.
- [ ] **Paso 4: ejecutar** `./gradlew :nucleo:test` → verde.
- [ ] **Paso 5: commit** `feat(028): estado de la app y reintentos manuales (T-08)`.

### T-09 [RF-05, RF-06, RF-08]: Módulo Android: Bluetooth SPP y almacén cifrado
Archivos:
- Crear: `apps/android/app/build.gradle.kts` (plugins `com.android.application`, `kotlin-android`, Compose;
  `minSdk 26`, `compileSdk 35`, dependencia `project(":nucleo")`), `app/src/main/AndroidManifest.xml` (permisos
  `BLUETOOTH`, `BLUETOOTH_ADMIN` hasta API 30 y `BLUETOOTH_CONNECT` desde API 31, `INTERNET`),
  `app/src/main/res/xml/network_security_config.xml`, `app/src/debug/res/xml/network_security_config.xml`
- Crear: `app/src/main/kotlin/com/restaurante/impresion/app/{ImpresoraBluetoothSpp.kt, AlmacenCifrado.kt}`
- Modificar: `settings.gradle.kts` (incluir `:app`)

Interfaces:
- Consume: `ImpresoraPuerto`, `ErrorImpresora`, `AlmacenVinculacion`, `AlmacenPreferencias`.
- Produce `class ImpresoraBluetoothSpp(contexto: Context, preferencias: AlmacenPreferencias) : ImpresoraPuerto`: abre
  un `BluetoothSocket` RFCOMM con el UUID SPP `00001101-0000-1000-8000-00805F9B34FB` a la impresora Activa, escribe los
  bytes y cierra; traduce `SecurityException` a `PermisoDenegado`, adaptador apagado o dispositivo ausente a
  `NoConectada` y `IOException` a `ErrorEnvio`.
- Produce `class AlmacenCifrado(contexto: Context) : AlmacenVinculacion, AlmacenPreferencias` con
  `EncryptedSharedPreferences` (clave maestra AES256-GCM en el Keystore).

Sin prueba automática nueva: los RF-05, RF-06 y RF-08 ya tienen pruebas en `nucleo` (T-06); esta tarea sólo los
conecta con Android. Verificación: compilar y revisar manualmente.
- [ ] **Paso 1:** añadir el módulo `app` y sus dependencias; el `network_security_config` de `main` prohíbe HTTP en
  claro y el de `debug` lo permite (RNF-01).
- [ ] **Paso 2: implementar** `ImpresoraBluetoothSpp` y `AlmacenCifrado` según las interfaces.
- [ ] **Paso 3: verificar** `cd apps/android && ./gradlew :app:assembleDebug` (necesita el SDK de Android; si no
  está disponible en el entorno, dejar constancia y que la ejecute el usuario) y `./gradlew :nucleo:test` → verde.
- [ ] **Paso 4: commit** `feat(028): Bluetooth SPP y almacén cifrado (T-09)`.

### T-10 [RF-01, RF-02, RF-04, RF-07, RF-15, RF-19, RF-20, RF-21, RF-22]: Interfaz Compose y documentación
Archivos:
- Crear: `app/src/main/kotlin/com/restaurante/impresion/app/{MainActivity.kt, AppImpresion.kt, ui/Vincular.kt,
  ui/Impresoras.kt, ui/Principal.kt, ui/Navegacion.kt}`
- Crear: `apps/android/README.md`
- Modificar: `docs/context/architecture-map.md`, `docs/context/glossary.md`

Interfaces:
- Consume: `ServicioVinculacion`, `ServicioImpresoras`, `EstadoApp`, `Orquestador`, `SesionVinculacion`,
  `PoliticaPantalla` y los adaptadores de T-09.
- `AppImpresion : Application` construye el grafo (OkHttp, almacén, sesión, procesador, orquestador) y lo expone a las
  pantallas.

Sin prueba automática nueva: los requisitos ya tienen pruebas en `nucleo` (T-01 a T-08); la capa visual se verifica a
mano con la lista de `apps/android/README.md`.
- [ ] **Paso 1:** pantalla **Vincular** (cuatro campos, «Pegar código» desde el portapapeles, «Vincular», mensajes de
  error de `Rechazada`) y navegación que vuelve a ella con el aviso de `Revincular` (RF-01, RF-02, RF-04).
- [ ] **Paso 2:** pantalla **Impresoras** (lista de emparejadas con la Activa marcada, «Imprimir prueba» con su
  resultado, solicitud del permiso `BLUETOOTH_CONNECT`) (RF-07).
- [ ] **Paso 3:** pantalla **Principal** (estado de conexión, Activa, aviso de «Elige una impresora para imprimir»,
  últimos 20 resultados, lista «Con fallo» con «Reintentar» y «Reintentar todos», `FLAG_KEEP_SCREEN_ON` según
  `PoliticaPantalla`) (RF-15, RF-19 a RF-22).
- [ ] **Paso 4:** `apps/android/README.md` con: cómo compilar (`./gradlew :app:assembleDebug`, SDK requerido), cómo
  vincular (de dónde sale el código en el backoffice, 43 caracteres, un solo uso), cómo operar y la **lista de
  verificación manual** con teléfono e impresora reales (emparejar, imprimir prueba, pedido nuevo con 2 tickets, apagar
  la impresora y reintentar, regenerar el código y ver el aviso, cerrar la app y reabrirla con pendientes, pantalla
  siempre encendida) y los límites de 03a (segundo plano y alertas son de 03b).
- [ ] **Paso 5:** `docs/context/architecture-map.md` (módulos `nucleo`/`app`, flujo con el hub) y
  `docs/context/glossary.md` («app de impresión», «vinculación», «impresora Activa», «SPP», «ciclo de la cola»).
- [ ] **Paso 6: verificar** `./gradlew :nucleo:test` → verde y, donde haya SDK, `./gradlew :app:assembleDebug`.
- [ ] **Paso 7: commit** `feat(028): interfaz Compose y documentación de la app (T-10)`.
