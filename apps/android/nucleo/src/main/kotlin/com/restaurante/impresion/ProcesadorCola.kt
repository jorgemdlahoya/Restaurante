package com.restaurante.impresion

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import java.time.Clock

/** Procesa la cola del servidor: reclama, imprime el ticket tal cual e informa el resultado. */
class ProcesadorCola(
    private val api: ClienteImpresionApi,
    private val impresora: ImpresoraPuerto,
    private val registro: Registro,
    private val espera: Espera,
    private val preferencias: AlmacenPreferencias,
    private val scope: CoroutineScope,
    private val reloj: Clock = Clock.systemUTC(),
) : SolicitudCiclo {
    private val _aviso = MutableStateFlow<String?>(null)

    /** Aviso para la interfaz; `null` si no hay ninguno. Sin impresora Activa pide elegir una (RF-15). */
    val aviso: StateFlow<String?> = _aviso

    private val _disponibilidad = MutableStateFlow<DisponibilidadImpresora>(DisponibilidadImpresora.SinComprobar)

    /** Lo último que se supo de la impresora (RF-08, RF-09). */
    val disponibilidad: StateFlow<DisponibilidadImpresora> = _disponibilidad

    private val _retenidos = MutableStateFlow(0)

    /** Trabajos `Pendiente`/`Enviado` retenidos porque la impresora no abrió o no tiene papel; con ella lista, 0. */
    val retenidos: StateFlow<Int> = _retenidos

    // Son avisos puntuales: sin replay; con búfer y DROP_OLDEST emitir nunca suspende.
    private val _fallosEnvio = MutableSharedFlow<String>(
        extraBufferCapacity = 64,
        onBufferOverflow = BufferOverflow.DROP_OLDEST,
    )

    /** Motivo de cada fallo al enviar un ticket a la impresora (RF-11). */
    val fallosEnvio: SharedFlow<String> = _fallosEnvio

    // Conflado: mientras corre un ciclo, cualquier número de solicitudes se reduce a UNA pasada más (RF-14).
    private val solicitudes = Channel<Unit>(Channel.CONFLATED)
    private val cerrojo = Any()
    private var consumidor: Job? = null
    private val enCurso = mutableSetOf<String>()

    // Una sola impresión a la vez, ya venga del ciclo o de un reintento manual.
    private val turno = Mutex()

    // Motivo del último fallo de cada trabajo en esta sesión (protegido por `cerrojo`); sólo texto corto.
    private val motivos = mutableMapOf<String, String>()
    private val _fallos = MutableStateFlow<List<FilaFallo>>(emptyList())

    /** Lista «Con fallo»: los `Fallido` del servidor, con el motivo de la sesión si se conoce (RF-20). */
    val fallos: StateFlow<List<FilaFallo>> = _fallos

    /**
     * Pide una pasada de la cola; no suspende. Un único consumidor, lanzado en el `scope` inyectado la primera vez
     * que se llama (arranque perezoso), ejecuta los ciclos de uno en uno, así que nunca se solapan. Si llegan
     * solicitudes durante un ciclo, se hace exactamente una pasada más al terminar (el aviso pudo llegar a mitad).
     *
     * El consumidor sobrevive a los fallos: una excepción inesperada se registra (sólo el nombre de la clase, nunca
     * su mensaje ni bytes del ticket) y espera la siguiente solicitud. Un `NoAutorizado` corta el ciclo en curso
     * (la sesión ya se invalidó sola) pero no mata al consumidor: tras volver a vincular, las nuevas solicitudes
     * funcionan. Una solicitud pendiente en ese momento no se descarta: se ejecuta y, sin sesión, termina de
     * inmediato con `NoAutorizado`, lo que evita perder una solicitud hecha justo tras revincular.
     */
    override fun solicitarCiclo() {
        synchronized(cerrojo) {
            if (consumidor == null) consumidor = scope.launch { consumir() }
        }
        solicitudes.trySend(Unit)
    }

    private suspend fun consumir() {
        for (solicitud in solicitudes) {
            try {
                ciclo()
            } catch (e: CancellationException) {
                throw e
            } catch (e: ErrorApi.NoAutorizado) {
                registro.info("Ciclo cortado: dispositivo no autorizado")
            } catch (e: Exception) {
                registro.error("Ciclo fallido: ${e::class.simpleName}", null)
            }
        }
    }

    // replay + DROP_OLDEST: emitir sin colector nunca suspende el ciclo.
    private val emisor = MutableSharedFlow<ResultadoTrabajo>(
        replay = 20,
        onBufferOverflow = BufferOverflow.DROP_OLDEST,
    )

    /** Un resultado por trabajo procesado (impreso o fallido, informado o no). */
    val resultados: SharedFlow<ResultadoTrabajo> = emisor

    /**
     * Una pasada: lista y procesa de uno en uno, en el orden del servidor, los trabajos `Pendiente` o `Enviado`
     * (los `Fallido` nunca se reclaman: RF-18), con una sola conexión a la impresora. Antes de reclamar cada uno se
     * consulta el papel. Si la impresora no abre o no tiene papel, los restantes no se reclaman ni se informan:
     * quedan [retenidos] (RF-08, RF-09). Un 409/404 al reclamar salta el trabajo; un fallo al enviar o un ticket
     * inválido se informan como `impreso:false` y el ciclo sigue, reabriendo la conexión tras un fallo de envío
     * (RF-11). Un 401 corta el ciclo (propaga `NoAutorizado`), igual que cualquier otro error de transporte al
     * reclamar. Nunca se registran los bytes del ticket.
     */
    internal suspend fun ciclo() {
        if (preferencias.leerActiva() == null) {
            // Sin impresora Activa no se reclama nada: reclamar sin poder imprimir dejaría el trabajo en limbo.
            _aviso.value = AVISO_SIN_ACTIVA
            _retenidos.value = 0
            _disponibilidad.value = DisponibilidadImpresora.SinComprobar
            return
        }
        _aviso.value = null
        val trabajos = api.listarTrabajos()
        reconstruirFallos(trabajos)
        val pendientes = trabajos.filter { it.estado == "Pendiente" || it.estado == "Enviado" }
        if (pendientes.isEmpty()) {
            _retenidos.value = 0
            return
        }
        // Se apartan antes de esperar el turno: otro ciclo simultáneo no los vuelve a tomar.
        val lote = synchronized(cerrojo) { pendientes.filter { enCurso.add(it.id) } }
        if (lote.isEmpty()) return
        val apartados = lote.mapTo(mutableSetOf()) { it.id }
        try {
            turno.withLock { procesarLote(lote, apartados) }
        } finally {
            synchronized(cerrojo) { enCurso.removeAll(apartados) }
        }
    }

    /**
     * Se llama con el turno tomado. Cada trabajo se libera (y sale de [apartados]) al terminarlo, para poder
     * reintentarlo ya sin que el final del ciclo libere una reserva ajena.
     */
    private suspend fun procesarLote(lote: List<TrabajoImpresion>, apartados: MutableSet<String>) {
        var conexion: ConexionImpresora? = null
        try {
            for ((i, trabajo) in lote.withIndex()) {
                val abierta = conexion ?: abrirImpresora()?.also { conexion = it }
                if (abierta == null || comprobarPapel(abierta) != null) {
                    _retenidos.value = lote.size - i
                    return
                }
                _disponibilidad.value = DisponibilidadImpresora.Lista
                _retenidos.value = 0
                if (!procesar(trabajo, abierta)) {
                    // Tras un fallo de envío la conexión no es de fiar: se reabre antes del siguiente.
                    abierta.close()
                    conexion = null
                }
                synchronized(cerrojo) {
                    enCurso.remove(trabajo.id)
                    apartados.remove(trabajo.id)
                }
            }
        } finally {
            conexion?.close()
        }
    }

    /** Si la impresora no abre, anota la indisponibilidad, avisa a [alFallar] con el motivo y devuelve `null`. */
    private suspend fun abrirImpresora(alFallar: (String) -> Unit = {}): ConexionImpresora? = try {
        impresora.abrir()
    } catch (e: ErrorImpresora) {
        anotarNoDisponible(e)
        alFallar(e.motivo)
        null
    }

    /** `null` si se puede imprimir; si no, anota la disponibilidad y devuelve el motivo. */
    private suspend fun comprobarPapel(conexion: ConexionImpresora): String? {
        val papel = try {
            conexion.consultarPapel()
        } catch (e: ErrorImpresora) {
            anotarNoDisponible(e)
            return e.motivo
        }
        if (papel != EstadoPapel.SinPapel) return null
        registro.info("Impresora sin papel: no se reclama")
        _disponibilidad.value = DisponibilidadImpresora.SinPapel
        return MOTIVO_SIN_PAPEL
    }

    private fun anotarNoDisponible(e: ErrorImpresora) {
        registro.info("Impresora no disponible: ${e.motivo}")
        _disponibilidad.value = DisponibilidadImpresora.NoDisponible(e.motivo)
    }

    /**
     * Reintento de un trabajo con su propia conexión. Un mismo trabajo no se procesa dos veces a la vez, y nunca se
     * imprime en paralelo con otro. Si la impresora no está disponible no se reclama ni se informa: sólo se anota el
     * motivo en su fila «Con fallo».
     */
    private suspend fun intentar(trabajo: TrabajoImpresion) {
        if (!synchronized(cerrojo) { enCurso.add(trabajo.id) }) return
        try {
            turno.withLock {
                val conexion = abrirImpresora { anotarMotivo(trabajo.id, it) } ?: return@withLock
                conexion.use {
                    val impedimento = comprobarPapel(it)
                    if (impedimento != null) {
                        anotarMotivo(trabajo.id, impedimento)
                    } else if (procesar(trabajo, it)) {
                        _disponibilidad.value = DisponibilidadImpresora.Lista
                    }
                }
            }
        } finally {
            synchronized(cerrojo) { enCurso.remove(trabajo.id) }
        }
    }

    private fun anotarMotivo(id: String, motivo: String) {
        synchronized(cerrojo) {
            motivos[id] = motivo
            _fallos.value = _fallos.value.map { if (it.trabajo.id == id) FilaFallo(it.trabajo, motivo) else it }
        }
    }

    /**
     * Abre la impresora Activa, consulta el papel y cierra, sólo para actualizar [disponibilidad] (RF-12): nunca
     * reclama ni informa. Toma el turno para no cruzarse con una impresión. Sin impresora Activa no hace nada. Un
     * error inesperado se registra (sólo el nombre de la clase) y no se propaga.
     */
    suspend fun comprobarImpresora() {
        try {
            turno.withLock {
                if (preferencias.leerActiva() == null) return@withLock
                abrirImpresora()?.use {
                    if (comprobarPapel(it) == null) _disponibilidad.value = DisponibilidadImpresora.Lista
                }
            }
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            registro.error("Comprobación fallida: ${e::class.simpleName}", null)
        }
    }

    /** Ejecuta [bloque] con el turno de impresión, para que nada más imprima a la vez (p. ej. la prueba). */
    suspend fun <T> enTurno(bloque: suspend () -> T): T = turno.withLock { bloque() }

    /** Vuelve a leer del servidor la lista «Con fallo» (al abrir la app). Un error de red la deja como estaba. */
    suspend fun refrescarFallos() {
        try {
            reconstruirFallos(api.listarTrabajos())
        } catch (e: CancellationException) {
            throw e
        } catch (e: ErrorApi.NoAutorizado) {
            throw e
        } catch (e: Exception) {
            registro.error("No se pudo leer la lista de fallos: ${e::class.simpleName}", null)
        }
    }

    /**
     * Reintento manual de un trabajo `Fallido` (RF-21): mismo paso que el ciclo (reclamar, imprimir, informar con
     * reintentos). Si ya no está `Fallido` en el servidor, o ya está en curso, no hace nada. 409/404 lo omiten; un
     * 401 propaga `NoAutorizado`.
     */
    suspend fun reintentar(id: String) {
        val trabajos = listarParaReintento() ?: return
        trabajos.firstOrNull { it.id == id && it.estado == "Fallido" }?.let { intentar(it) }
    }

    /** Reintenta en orden todos los `Fallido` del servidor; los que vuelven a fallar quedan con su nuevo motivo. */
    suspend fun reintentarTodos() {
        val trabajos = listarParaReintento() ?: return
        for (trabajo in trabajos) {
            if (trabajo.estado == "Fallido") intentar(trabajo)
        }
    }

    private suspend fun listarParaReintento(): List<TrabajoImpresion>? {
        if (preferencias.leerActiva() == null) {
            _aviso.value = AVISO_SIN_ACTIVA
            return null
        }
        return try {
            api.listarTrabajos().also { reconstruirFallos(it) }
        } catch (e: CancellationException) {
            throw e
        } catch (e: ErrorApi.NoAutorizado) {
            throw e
        } catch (e: Exception) {
            registro.error("Reintento fallido: ${e::class.simpleName}", null)
            null
        }
    }

    /**
     * Descarta lo que se sabía de los trabajos (retenidos y «Con fallo») y de la disponibilidad de la impresora antes de
     * otra vinculación: así no se vuelve a anotar un fallo viejo.
     */
    internal fun olvidarTrabajos() {
        _disponibilidad.value = DisponibilidadImpresora.SinComprobar
        synchronized(cerrojo) {
            motivos.clear()
            _fallos.value = emptyList()
            _retenidos.value = 0
        }
    }

    private fun reconstruirFallos(trabajos: List<TrabajoImpresion>) {
        synchronized(cerrojo) {
            _fallos.value = trabajos.filter { it.estado == "Fallido" }.map { FilaFallo(it, motivos[it.id]) }
        }
    }

    private fun actualizarFallos(trabajo: TrabajoImpresion, impreso: Boolean, motivo: String?, aceptado: Boolean) {
        synchronized(cerrojo) {
            val sinEste = _fallos.value.filter { it.trabajo.id != trabajo.id }
            if (impreso) {
                motivos.remove(trabajo.id)
                _fallos.value = sinEste
            } else if (aceptado) {
                motivos[trabajo.id] = motivo.orEmpty()
                val fila = FilaFallo(trabajo.copy(estado = "Fallido"), motivo)
                val i = _fallos.value.indexOfFirst { it.trabajo.id == trabajo.id }
                _fallos.value = if (i >= 0) _fallos.value.toMutableList().also { it[i] = fila } else sinEste + fila
            }
        }
    }

    /** Reclama, envía e informa. Devuelve `false` sólo si falló el envío por [conexion]. */
    private suspend fun procesar(trabajo: TrabajoImpresion, conexion: ConexionImpresora): Boolean {
        val reclamado = try {
            api.reclamar(trabajo.id)
        } catch (e: ErrorApi.Conflicto) {
            registro.info("Trabajo ${trabajo.id} no reclamado: lo tiene otro dispositivo o fue cancelado")
            return true
        } catch (e: ErrorApi.NoEncontrado) {
            registro.info("Trabajo ${trabajo.id} no reclamado: no encontrado")
            return true
        } catch (e: ErrorApi.TicketInvalido) {
            registro.info("Trabajo ${trabajo.id} con ticket inválido: no se imprime")
            informar(trabajo, impreso = false, motivo = MOTIVO_TICKET_INVALIDO)
            return true
        }
        try {
            conexion.enviar(reclamado.ticket)
        } catch (e: ErrorImpresora) {
            registro.info("Trabajo ${trabajo.id} no impreso: ${e.motivo}")
            _fallosEnvio.tryEmit(e.motivo)
            informar(trabajo, impreso = false, motivo = e.motivo)
            return false
        }
        registro.info("Trabajo ${trabajo.id} impreso")
        informar(trabajo, impreso = true, motivo = null)
        return true
    }

    /**
     * Informa el resultado con hasta 3 intentos (esperas de 1000 y 2000 ms) ante errores de red/5xx, sin volver a
     * imprimir. 409/404: se da por terminado. 401: propaga. Si no llega, el resultado se emite con aviso.
     */
    private suspend fun informar(trabajo: TrabajoImpresion, impreso: Boolean, motivo: String?) {
        var motivoFinal = motivo
        var intento = 1
        var aceptado = false
        while (true) {
            try {
                api.informarResultado(trabajo.id, impreso)
                aceptado = true
                break
            } catch (e: ErrorApi.Conflicto) {
                registro.info("Resultado del trabajo ${trabajo.id} no aceptado: no está reclamado por este dispositivo")
                break
            } catch (e: ErrorApi.NoEncontrado) {
                registro.info("Resultado del trabajo ${trabajo.id} no aceptado: no encontrado")
                break
            } catch (e: ErrorApi.ErrorRed) {
                if (intento == INTENTOS_INFORME) {
                    registro.error("No se pudo informar el resultado del trabajo ${trabajo.id}", null)
                    motivoFinal = MOTIVO_INFORME_FALLIDO
                    break
                }
                espera.esperar(ESPERAS_INFORME_MS[intento - 1])
                intento++
            }
        }
        actualizarFallos(trabajo, impreso, motivoFinal, aceptado)
        emisor.emit(ResultadoTrabajo(trabajo, impreso, motivoFinal, reloj.instant()))
    }

    private companion object {
        const val INTENTOS_INFORME = 3
        val ESPERAS_INFORME_MS = longArrayOf(1000, 2000)
        const val AVISO_SIN_ACTIVA = "Elige una impresora para imprimir"
        const val MOTIVO_TICKET_INVALIDO = "Ticket inválido"
        const val MOTIVO_INFORME_FALLIDO = "No se pudo informar el resultado"
    }
}
