package com.restaurante.impresion.dobles

import com.restaurante.impresion.ConexionHub
import kotlinx.coroutines.CompletableDeferred

/** Hub de prueba: falla las veces/errores que se le encolen y permite simular avisos y caídas. */
class ConexionHubFalsa : ConexionHub {
    val fallos = ArrayDeque<Throwable>()
    var intentos = 0
        private set
    var cierres = 0
        private set
    private var nuevoPedido: () -> Unit = {}
    private var cerrado: (Throwable?) -> Unit = {}

    override suspend fun conectar() {
        intentos++
        fallos.removeFirstOrNull()?.let { throw it }
    }

    /** Si no es nulo, cada cierre espera a que se complete (para arrancar a mitad de una parada). */
    var compuertaCierre: CompletableDeferred<Unit>? = null

    override suspend fun cerrar() {
        compuertaCierre?.await()
        cierres++
    }

    override fun alRecibirNuevoPedido(accion: () -> Unit) { nuevoPedido = accion }

    override fun alCerrarse(accion: (Throwable?) -> Unit) { cerrado = accion }

    fun emitirNuevoPedido() = nuevoPedido()

    fun simularCaida() = cerrado(null)
}
