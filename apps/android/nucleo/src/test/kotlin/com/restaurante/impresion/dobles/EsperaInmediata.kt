package com.restaurante.impresion.dobles

import com.restaurante.impresion.Espera

/** Espera de prueba: no duerme, sólo anota cuántos milisegundos se habrían esperado. */
class EsperaInmediata : Espera {
    val esperas = mutableListOf<Long>()

    override suspend fun esperar(milisegundos: Long) {
        esperas += milisegundos
    }
}
