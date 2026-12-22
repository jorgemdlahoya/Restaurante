package com.restaurante.impresion

import kotlinx.serialization.Serializable

enum class TipoEvento { ImpresoraNoDisponible, SinPapel, ImpresoraLista, ErrorEnvio, ConexionPerdida, ConexionRestablecida }

/** Un apunte del registro de fallos; [instante] en ISO-8601. Sin código, ticket ni datos de clientes (RNF-03). */
@Serializable
data class EventoFallo(val instante: String, val tipo: TipoEvento, val motivo: String)

/** Dónde se conservan los eventos entre arranques (RF-18). */
interface AlmacenEventos {
    fun leer(): List<EventoFallo>
    fun guardar(eventos: List<EventoFallo>)
}
