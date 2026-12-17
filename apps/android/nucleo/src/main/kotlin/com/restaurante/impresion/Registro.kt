package com.restaurante.impresion

interface Registro {
    fun info(mensaje: String)
    fun error(mensaje: String, causa: Throwable? = null)
}

/** Sustituye cada secreto por `***` antes de reenviar al destino (Art. 1, RNF-01). */
class RegistroSeguro(
    private val destino: Registro,
    private val secretos: () -> List<String>,
) : Registro {
    override fun info(mensaje: String) = destino.info(ocultar(mensaje))

    override fun error(mensaje: String, causa: Throwable?) = destino.error(ocultar(mensaje), causa)

    private fun ocultar(texto: String): String =
        secretos().filter { it.isNotEmpty() }.fold(texto) { acc, s -> acc.replace(s, "***") }
}
