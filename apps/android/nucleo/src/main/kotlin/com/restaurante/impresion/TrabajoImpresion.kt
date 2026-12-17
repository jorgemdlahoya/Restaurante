package com.restaurante.impresion

import kotlinx.serialization.Serializable

@Serializable
data class TrabajoImpresion(
    val id: String,
    val pedidoId: String,
    val numeroOrden: String,
    val estacion: String,
    val estado: String,
    val intentos: Int,
)

/** Trabajo reclamado con los bytes ESC/POS ya decodificados; no se registran (RNF-01). */
class TrabajoReclamado(val trabajo: TrabajoImpresion, val ticket: ByteArray) {
    override fun toString(): String = "TrabajoReclamado(trabajo=$trabajo, ticket=[${ticket.size} bytes])"
}
