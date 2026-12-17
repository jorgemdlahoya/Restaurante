package com.restaurante.impresion

/** Esperas entre intentos de reconexión del hub (RF-17). */
object PoliticaReconexion {
    val esperasMs: List<Long> = listOf(1000L, 2000L, 4000L, 8000L, 16000L, 30000L)

    /** `intento` empieza en 0 (la primera espera tras un fallo es 1000 ms); a partir del 6.º, siempre 30000. */
    fun espera(intento: Int): Long = esperasMs[intento.coerceIn(0, esperasMs.lastIndex)]
}
