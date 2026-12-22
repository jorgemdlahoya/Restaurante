package com.restaurante.impresion

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch

/**
 * Une todo lo que el servicio en primer plano mantiene vivo mientras hay vinculación (RF-01): hub y ciclo de la cola,
 * comprobaciones periódicas, alarma y registro de fallos. Al desvincular o con un 401 lo detiene todo (RF-04).
 */
class MotorImpresion(
    private val sesion: SesionVinculacion,
    private val cliente: ClienteTiempoReal,
    private val procesador: ProcesadorCola,
    private val registroFallos: RegistroFallos,
    private val scopePadre: CoroutineScope,
) {
    /** Lo que vive entre un arranque y su parada. */
    private class Ejecucion(val scope: CoroutineScope, val politica: PoliticaAlarma)

    private val _activo = MutableStateFlow(false)
    val activo: StateFlow<Boolean> = _activo.asStateFlow()

    private val _alarma = MutableStateFlow(EstadoAlarma.EN_CALMA)
    val alarma: StateFlow<EstadoAlarma> = _alarma.asStateFlow()

    private val cerrojo = Any()
    private var ejecucion: Ejecucion? = null

    /** Espera a que se borre la vinculación y detiene; termina cuando el hub de esa ejecución ya está cerrado. */
    private var vigilancia: Job? = null

    /** Idempotente: sin vinculación, o ya en marcha, no hace nada. */
    fun iniciar() {
        synchronized(cerrojo) {
            if (ejecucion != null || sesion.actual.value == null) return
            val paradaAnterior = vigilancia
            // Lo retenido y los fallos de la vinculación anterior no deben disparar la alarma de esta.
            if (paradaAnterior != null) procesador.olvidarTrabajos()

            val scope = CoroutineScope(
                scopePadre.coroutineContext + SupervisorJob(scopePadre.coroutineContext[Job]),
            )
            val politica = PoliticaAlarma(
                procesador.retenidos,
                procesador.disponibilidad,
                procesador.fallos,
                cliente.estado,
                scope,
            )
            val nueva = Ejecucion(scope, politica)
            ejecucion = nueva
            _activo.value = true

            scope.launch(start = CoroutineStart.UNDISPATCHED) {
                politica.estado.collect { publicar(nueva, it) }
            }
            // Se suscribe antes que el orquestador: al desvincular, la parada va por delante y no se anota como caída.
            vigilancia = scopePadre.launch(start = CoroutineStart.UNDISPATCHED) {
                sesion.actual.first { it == null }
                detener(nueva)
            }
            scope.launch(start = CoroutineStart.UNDISPATCHED) {
                // Si el hub anterior aún se está cerrando, arrancar ya podría acabar cerrando el nuevo (y ese cierre se
                // anotaría como una conexión perdida).
                paradaAnterior?.join()
                ObservadorFallos(procesador.disponibilidad, cliente.estado, procesador.fallosEnvio, registroFallos)
                    .iniciar(scope)
                Orquestador(sesion, cliente, procesador).iniciar(scope)
                ProgramadorComprobaciones(procesador).iniciar(scope)
            }
        }
    }

    fun silenciar() {
        synchronized(cerrojo) { ejecucion?.politica?.silenciar() }
    }

    fun debeArrancarAlEncender(): Boolean = sesion.actual.value != null

    /** Una emisión tardía de una política ya cancelada no puede volver a encender la alarma. */
    private fun publicar(origen: Ejecucion, estado: EstadoAlarma) {
        synchronized(cerrojo) { if (ejecucion === origen) _alarma.value = estado }
    }

    private suspend fun detener(actual: Ejecucion) {
        synchronized(cerrojo) {
            actual.scope.cancel()
            actual.politica.detener()
            ejecucion = null
            _alarma.value = EstadoAlarma.EN_CALMA
            _activo.value = false
        }
        cliente.detener()
    }
}
