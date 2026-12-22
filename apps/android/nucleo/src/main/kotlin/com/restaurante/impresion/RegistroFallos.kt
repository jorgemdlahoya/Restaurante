package com.restaurante.impresion

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.time.Clock
import java.time.Instant

/**
 * Texto del evento en la pantalla «Registro» (RF-19): el mismo motivo puede venir de la impresora no disponible o de un
 * ticket que falló, así que esos dos tipos llevan prefijo; el motivo de los demás ya se explica solo.
 */
fun EventoFallo.textoParaPantalla(): String = when (tipo) {
    TipoEvento.ImpresoraNoDisponible -> "No disponible: $motivo"
    TipoEvento.ErrorEnvio -> "Ticket con fallo: $motivo"
    TipoEvento.SinPapel,
    TipoEvento.ImpresoraLista,
    TipoEvento.ConexionPerdida,
    TipoEvento.ConexionRestablecida,
    -> motivo
}

/**
 * Registro local de fallos: los últimos 200 eventos, el más reciente primero (RF-18, RF-19). Un almacén que falla no
 * lo detiene: sigue en memoria.
 */
class RegistroFallos(
    private val almacen: AlmacenEventos,
    private val reloj: Clock,
    private val registro: Registro,
) {
    private val _eventos = MutableStateFlow(releer())
    val eventos: StateFlow<List<EventoFallo>> = _eventos.asStateFlow()

    /** Sincronizado para que el orden guardado sea el mismo que el publicado. */
    @Synchronized
    fun anotar(tipo: TipoEvento, motivo: String) {
        val evento = EventoFallo(Instant.now(reloj).toString(), tipo, motivo)
        val nuevos = (listOf(evento) + _eventos.value).take(MAXIMO_EVENTOS)
        _eventos.value = nuevos
        try {
            almacen.guardar(nuevos)
        } catch (e: Exception) {
            registro.error("No se pudo guardar el registro de fallos: ${e.javaClass.simpleName}")
        }
    }

    private fun releer(): List<EventoFallo> = try {
        almacen.leer().take(MAXIMO_EVENTOS)
    } catch (e: Exception) {
        registro.error("No se pudo leer el registro de fallos: ${e.javaClass.simpleName}")
        emptyList()
    }

    private companion object {
        const val MAXIMO_EVENTOS = 200
    }
}
