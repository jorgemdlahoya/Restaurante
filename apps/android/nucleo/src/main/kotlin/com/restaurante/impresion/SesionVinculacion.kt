package com.restaurante.impresion

import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow

enum class EventoSesion(val texto: String) {
    Revincular("Esta impresora ya no está vinculada: vuelve a vincularla"),
}

/** Vinculación vigente del dispositivo: única fuente de verdad sobre si hay sesión activa. */
class SesionVinculacion(private val almacen: AlmacenVinculacion) {
    private val _actual = MutableStateFlow(almacen.leer())
    val actual: StateFlow<Vinculacion?> = _actual.asStateFlow()

    private val _eventos = MutableSharedFlow<EventoSesion>(extraBufferCapacity = 8)
    val eventos: SharedFlow<EventoSesion> = _eventos.asSharedFlow()

    fun establecer(v: Vinculacion) {
        almacen.guardar(v)
        _actual.value = v
    }

    fun desvincular() {
        almacen.borrar()
        _actual.value = null
    }

    fun invalidarPorNoAutorizado() {
        desvincular()
        _eventos.tryEmit(EventoSesion.Revincular)
    }
}
