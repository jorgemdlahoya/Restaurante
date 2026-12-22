package com.restaurante.impresion.dobles

import com.restaurante.impresion.ConexionHub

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

    override suspend fun cerrar() {
        cierres++
    }

    override fun alRecibirNuevoPedido(accion: () -> Unit) { nuevoPedido = accion }

    override fun alCerrarse(accion: (Throwable?) -> Unit) { cerrado = accion }

    fun emitirNuevoPedido() = nuevoPedido()

    fun simularCaida() = cerrado(null)
}
