package com.restaurante.impresion

import java.io.ByteArrayOutputStream

/** Ticket fijo de prueba ESC/POS: inicializa, selecciona CP858, imprime texto con Ñ y acentos, avanza y corta. */
object TicketPrueba {
    private val cp858 = charset("Cp858")

    private fun charset(nombre: String) = java.nio.charset.Charset.forName(nombre)

    fun bytes(): ByteArray {
        val salida = ByteArrayOutputStream()
        salida.write(byteArrayOf(0x1B, 0x40, 0x1B, 0x74, 0x13))
        val texto = "PRUEBA DE IMPRESIÓN\nSEÑOR NIÑO: ñandú, café, está, acción\n¿Funciona?\n"
        salida.write(texto.toByteArray(cp858))
        salida.write(byteArrayOf(0x0A))
        salida.write(byteArrayOf(0x1D, 0x56, 0x42, 0x03))
        return salida.toByteArray()
    }
}
