package com.restaurante.impresion

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

/**
 * Mantiene el hub conectado: reconecta con `PoliticaReconexion` (intento 0 = primera espera, 1000 ms; se reinicia
 * tras cada conexión lograda) y emite un aviso por cada `NuevoPedidoGuardado`. Un 401 al conectar invalida la
 * vinculación y no reintenta; sin vinculación o tras `detener()` tampoco se reintenta. Los registros llevan sólo
 * el nombre de la clase del error: nunca el mensaje, el código ni la URL (Art. 1).
 */
class ClienteTiempoReal(
    private val conexion: ConexionHub,
    private val espera: Espera,
    private val registro: Registro,
    private val sesion: SesionVinculacion,
) {
    private val _avisos = MutableSharedFlow<Unit>(extraBufferCapacity = 64, onBufferOverflow = BufferOverflow.DROP_OLDEST)
    val avisos: SharedFlow<Unit> = _avisos

    private val _estado = MutableStateFlow(EstadoConexion.SinConexion)
    val estado: StateFlow<EstadoConexion> = _estado.asStateFlow()

    private val _conexiones = MutableSharedFlow<Unit>(extraBufferCapacity = 64, onBufferOverflow = BufferOverflow.DROP_OLDEST)

    /** Una emisión por cada conexión lograda (inicial o reconexión); no se pierde por la fusión de `estado`. */
    val conexiones: SharedFlow<Unit> = _conexiones

    private val cierres = Channel<Unit>(Channel.CONFLATED)
    private val cerrojo = Any()
    private var bucle: Job? = null

    init {
        conexion.alRecibirNuevoPedido { _avisos.tryEmit(Unit) }
        conexion.alCerrarse { cierres.trySend(Unit) }
    }

    fun iniciar(scope: CoroutineScope) {
        synchronized(cerrojo) {
            if (bucle?.isActive == true) return
            bucle = scope.launch { reconectar() }
        }
    }

    suspend fun detener() {
        val job = synchronized(cerrojo) { bucle.also { bucle = null } }
        job?.cancel()
        job?.join()
        try {
            conexion.cerrar()
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            registro.error("Cierre del hub fallido: ${e::class.simpleName}", null)
        }
        _estado.value = EstadoConexion.SinConexion
    }

    private suspend fun reconectar() {
        var intento = 0
        while (true) {
            val usada = sesion.actual.value ?: break
            while (cierres.tryReceive().isSuccess) { /* descarta cierres de conexiones anteriores */ }
            try {
                conexion.conectar()
                _estado.value = EstadoConexion.Conectado
                _conexiones.tryEmit(Unit)
                intento = 0
                cierres.receive()
                registro.info("Hub desconectado")
            } catch (e: CancellationException) {
                throw e
            } catch (e: ErrorApi.NoAutorizado) {
                registro.info("Hub rechazado: dispositivo no autorizado")
                sesion.invalidarPorNoAutorizado(usada)
                _estado.value = EstadoConexion.SinConexion
                return
            } catch (e: Exception) {
                registro.error("Conexión al hub fallida: ${e::class.simpleName}", null)
            }
            _estado.value = EstadoConexion.Reconectando
            if (sesion.actual.value == null) break
            espera.esperar(PoliticaReconexion.espera(intento))
            intento++
        }
        _estado.value = EstadoConexion.SinConexion
    }
}
