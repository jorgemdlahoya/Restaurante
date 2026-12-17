package com.restaurante.impresion.dobles

import com.restaurante.impresion.ErrorImpresora
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ImpresoraPuerto

/**
 * Impresora de prueba: guarda los bytes recibidos y anota cada impresión en la bitácora común.
 * Si `falla` no es nulo, lanza ese error en cada intento (sin guardar nada).
 */
class ImpresoraFalsa(
    private val bitacora: MutableList<String> = mutableListOf(),
    var falla: ErrorImpresora? = null,
) : ImpresoraPuerto {
    val impresiones = mutableListOf<ByteArray>()
    var intentos = 0
        private set

    override suspend fun imprimir(bytes: ByteArray) {
        intentos++
        falla?.let { throw it }
        impresiones += bytes
        bitacora += "imprimir"
    }

    override fun listarEmparejadas(): List<ImpresoraEmparejada> = emptyList()
}
