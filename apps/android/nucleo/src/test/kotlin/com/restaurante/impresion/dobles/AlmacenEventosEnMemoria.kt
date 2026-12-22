package com.restaurante.impresion.dobles

import com.restaurante.impresion.AlmacenEventos
import com.restaurante.impresion.EventoFallo

class AlmacenEventosEnMemoria : AlmacenEventos {
    var guardados: List<EventoFallo> = emptyList()
        private set

    /** Simulan un archivo dañado o un disco que no deja escribir. */
    var fallaAlLeer = false
    var fallaAlGuardar = false

    override fun leer(): List<EventoFallo> {
        check(!fallaAlLeer) { "archivo dañado" }
        return guardados
    }

    override fun guardar(eventos: List<EventoFallo>) {
        check(!fallaAlGuardar) { "disco lleno" }
        guardados = eventos.toList()
    }
}
