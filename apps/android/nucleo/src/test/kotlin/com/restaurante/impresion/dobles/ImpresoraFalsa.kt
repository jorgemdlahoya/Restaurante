package com.restaurante.impresion.dobles

import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ImpresoraPuerto

/** Impresora de prueba: guarda los bytes recibidos y anota cada impresión en la bitácora común. */
class ImpresoraFalsa(private val bitacora: MutableList<String> = mutableListOf()) : ImpresoraPuerto {
    val impresiones = mutableListOf<ByteArray>()

    override suspend fun imprimir(bytes: ByteArray) {
        impresiones += bytes
        bitacora += "imprimir"
    }

    override fun listarEmparejadas(): List<ImpresoraEmparejada> = emptyList()
}
