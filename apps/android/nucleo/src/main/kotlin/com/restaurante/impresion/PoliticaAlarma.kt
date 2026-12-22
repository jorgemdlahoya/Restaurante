package com.restaurante.impresion

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

/** [activa] mientras haya [motivos]; [sonando] además exige que no esté silenciada. */
data class EstadoAlarma(val activa: Boolean, val sonando: Boolean, val motivos: List<String>) {
    companion object {
        /** Sin alarma. */
        val EN_CALMA = EstadoAlarma(activa = false, sonando = false, motivos = emptyList())
    }
}

/**
 * Decide cuándo hay alarma: tickets retenidos, trabajos con fallo o 2 min seguidos sin conexión (RF-13, RF-14,
 * RF-16). Silenciarla calla el sonido 5 min sin quitar la alerta (RF-15).
 */
class PoliticaAlarma(
    private val retenidos: StateFlow<Int>,
    private val disponibilidad: StateFlow<DisponibilidadImpresora>,
    private val fallos: StateFlow<List<FilaFallo>>,
    private val conexion: StateFlow<EstadoConexion>,
    scope: CoroutineScope,
) {
    private val _estado = MutableStateFlow(EstadoAlarma.EN_CALMA)
    val estado: StateFlow<EstadoAlarma> = _estado.asStateFlow()

    /** Marca del silencio en curso, `null` si no lo hay; cada marca nueva reinicia la espera. */
    private val silencio = MutableStateFlow<Any?>(null)
    private val sinServidor = MutableStateFlow(false)

    private val observacion = scope.launch {
        launch { vigilarConexion() }
        launch { vencerSilencio() }
        combine(retenidos, disponibilidad, fallos, sinServidor, silencio) { n, impresora, conFallo, caida, marca ->
            val motivos = motivos(n, impresora, conFallo.size, caida)
            val activa = motivos.isNotEmpty()
            EstadoAlarma(activa, activa && marca == null, motivos)
        }.collect { nuevo ->
            // Resuelto el problema, el silencio pendiente se descarta para que el siguiente suene enseguida.
            if (!nuevo.activa) silencio.value = null
            _estado.value = nuevo
        }
    }

    fun silenciar() {
        silencio.value = Any()
    }

    fun detener() {
        observacion.cancel()
        _estado.value = EstadoAlarma.EN_CALMA
    }

    private suspend fun vigilarConexion() {
        // Pasar de «Reconectando» a «Sin conexión» no reinicia la cuenta: sólo lo hace volver a «Conectado».
        conexion.map { it != EstadoConexion.Conectado }.distinctUntilChanged().collectLatest { caida ->
            if (caida) delay(UMBRAL_SIN_CONEXION_MS)
            sinServidor.value = caida
        }
    }

    private suspend fun vencerSilencio() {
        silencio.collectLatest { marca ->
            if (marca != null) {
                delay(SILENCIO_MS)
                silencio.value = null
            }
        }
    }

    private fun motivos(retenidos: Int, impresora: DisponibilidadImpresora, conFallo: Int, caida: Boolean) =
        buildList {
            if (retenidos > 0) {
                add(
                    if (impresora == DisponibilidadImpresora.SinPapel) {
                        motivoImpresoraSinPapel(retenidos)
                    } else {
                        motivoImpresoraNoDisponible(retenidos)
                    },
                )
            }
            if (conFallo > 0) add(ticketsConFallo(conFallo))
            if (caida) add(MOTIVO_SIN_CONEXION)
        }

    private companion object {
        const val UMBRAL_SIN_CONEXION_MS = 120_000L
        const val SILENCIO_MS = 300_000L
    }
}
