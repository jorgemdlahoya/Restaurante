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
     * (los `Fallido` nunca se reclaman: RF-18). Un 409/404 al reclamar salta el trabajo; un fallo de la impresora o
     * un ticket inválido se informan como `impreso:false` y el ciclo sigue. Un 401 corta el ciclo (propaga
     * `NoAutorizado`), igual que cualquier otro error de transporte al reclamar.
     * Nunca se registran los bytes del ticket.
     */
    internal suspend fun ciclo() {
        if (preferencias.leerActiva() == null) {
            // Sin impresora Activa no se reclama nada: reclamar sin poder imprimir dejaría el trabajo en limbo.
            _aviso.value = AVISO_SIN_ACTIVA
            return
        }
        _aviso.value = null
        val trabajos = api.listarTrabajos()
        reconstruirFallos(trabajos)
        for (trabajo in trabajos) {
            if (trabajo.estado != "Pendiente" && trabajo.estado != "Enviado") continue
            intentar(trabajo)
        }
    }

    /** Un mismo trabajo no se procesa dos veces a la vez, y nunca se imprime en paralelo con otro. */
    private suspend fun intentar(trabajo: TrabajoImpresion) {
        if (!synchronized(cerrojo) { enCurso.add(trabajo.id) }) return
        try {
            turno.withLock { procesar(trabajo) }
        } finally {
            synchronized(cerrojo) { enCurso.remove(trabajo.id) }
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

    private suspend fun procesar(trabajo: TrabajoImpresion) {
        val reclamado = try {
            api.reclamar(trabajo.id)
        } catch (e: ErrorApi.Conflicto) {
            registro.info("Trabajo ${trabajo.id} no reclamado: lo tiene otro dispositivo o fue cancelado")
            return
        } catch (e: ErrorApi.NoEncontrado) {
            registro.info("Trabajo ${trabajo.id} no reclamado: no encontrado")
            return
        } catch (e: ErrorApi.TicketInvalido) {
            registro.info("Trabajo ${trabajo.id} con ticket inválido: no se imprime")
            informar(trabajo, impreso = false, motivo = MOTIVO_TICKET_INVALIDO)
            return
        }
        try {
            impresora.imprimir(reclamado.ticket)
        } catch (e: ErrorImpresora) {
            registro.info("Trabajo ${trabajo.id} no impreso: ${e.motivo}")
            informar(trabajo, impreso = false, motivo = e.motivo)
            return
        }
        registro.info("Trabajo ${trabajo.id} impreso")
        informar(trabajo, impreso = true, motivo = null)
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
