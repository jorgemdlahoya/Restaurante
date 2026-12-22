package com.restaurante.impresion

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

/**
 * Con trabajos retenidos pide un ciclo cada 10 s (RF-10); sin ellos comprueba la impresora cada 60 s, sólo para
 * mostrar su estado (RF-12).
 */
class ProgramadorComprobaciones(private val procesador: ProcesadorCola) {
    fun iniciar(scope: CoroutineScope): Job = scope.launch {
        // Al pasar de sin retenidos a con ellos (o al revés) se abandona la espera en curso y se cuenta de nuevo.
        procesador.retenidos.map { it > 0 }.distinctUntilChanged().collectLatest { hayRetenidos ->
            while (true) {
                if (hayRetenidos) {
                    delay(REINTENTO_CON_RETENIDOS_MS)
                    procesador.solicitarCiclo()
                } else {
                    delay(COMPROBACION_SIN_TRABAJOS_MS)
                    procesador.comprobarImpresora()
                }
            }
        }
    }

    private companion object {
        const val REINTENTO_CON_RETENIDOS_MS = 10_000L
        const val COMPROBACION_SIN_TRABAJOS_MS = 60_000L
    }
}
