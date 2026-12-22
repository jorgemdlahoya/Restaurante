package com.restaurante.impresion

import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.receiveAsFlow

enum class EventoSesion(val texto: String) {
    Revincular("Esta impresora ya no está vinculada: vuelve a vincularla"),
}

/** Vinculación vigente del dispositivo: única fuente de verdad sobre si hay sesión activa. */
class SesionVinculacion(private val almacen: AlmacenVinculacion) {
    private val _actual = MutableStateFlow(almacen.leer())
    val actual: StateFlow<Vinculacion?> = _actual.asStateFlow()

    // Conflated: el aviso queda en espera hasta que la UI lo recoja y se consume una sola vez.
    private val _eventos = Channel<EventoSesion>(Channel.CONFLATED)
    val eventos: Flow<EventoSesion> = _eventos.receiveAsFlow()

    private val cerrojo = Any()

    fun establecer(v: Vinculacion) = synchronized(cerrojo) {
        almacen.guardar(v)
        _actual.value = v
    }

    fun desvincular() = synchronized(cerrojo) {
        almacen.borrar()
        _actual.value = null
    }

    /** Invalida sólo si `usada` sigue siendo la vinculación vigente: un 401 tardío no borra una nueva. */
    fun invalidarPorNoAutorizado(usada: Vinculacion) = synchronized(cerrojo) {
        if (_actual.value == usada) {
            desvincular()
            _eventos.trySend(EventoSesion.Revincular)
        }
    }
}
