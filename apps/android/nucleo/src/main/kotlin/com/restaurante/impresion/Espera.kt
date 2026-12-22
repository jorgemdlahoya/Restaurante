package com.restaurante.impresion

/** Puerto de espera inyectable (Art. 3): permite probar los reintentos sin dormir. */
fun interface Espera {
    suspend fun esperar(milisegundos: Long)
}
