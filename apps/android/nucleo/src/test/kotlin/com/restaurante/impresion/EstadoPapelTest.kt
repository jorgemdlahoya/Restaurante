package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.ImpresoraFalsa
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class EstadoPapelTest {

    @Test
    @DisplayName("029/RF-09: interpreta la respuesta de DLE EOT 4 (con papel, sin papel, bits fijos incorrectos, nula)")
    fun interpretaRespuesta() {
        assertEquals(EstadoPapel.ConPapel, EstadoPapel.desdeRespuesta(0x12))
        assertEquals(EstadoPapel.SinPapel, EstadoPapel.desdeRespuesta(0x72))
        assertEquals(EstadoPapel.ConPapel, EstadoPapel.desdeRespuesta(0x1E)) // papel por acabarse
        assertEquals(EstadoPapel.Desconocido, EstadoPapel.desdeRespuesta(0x00))
        assertEquals(EstadoPapel.Desconocido, EstadoPapel.desdeRespuesta(0xFF.toByte()))
        assertEquals(EstadoPapel.Desconocido, EstadoPapel.desdeRespuesta(null))
        assertArrayEquals(byteArrayOf(0x10, 0x04, 0x04), EstadoPapel.CONSULTA)
    }

    @Test
    @DisplayName("029/RF-09: imprimir abre una conexión, envía los bytes y la cierra, también si el envío falla")
    fun imprimirAbreEnviaYCierra() = runTest {
        val bitacora = mutableListOf<String>()
        val impresora = ImpresoraFalsa(bitacora)
        val ticket = byteArrayOf(1, 2, 3)

        impresora.imprimir(ticket)

        assertEquals(listOf("abrir", "imprimir", "cerrar"), bitacora)
        assertArrayEquals(ticket, impresora.impresiones.single())

        bitacora.clear()
        impresora.falla = ErrorImpresora.ErrorEnvio()
        val error = runCatching { impresora.imprimir(ticket) }.exceptionOrNull()

        assertEquals(impresora.falla, error)
        assertEquals(listOf("abrir", "cerrar"), bitacora)
    }

    @Test
    @DisplayName("029/RF-09: la consulta del papel va aparte del ticket")
    fun consultaDePapelAparte() = runTest {
        val bitacora = mutableListOf<String>()
        val impresora = ImpresoraFalsa(bitacora).apply { papel = EstadoPapel.SinPapel }

        val leido = impresora.abrir().use { it.consultarPapel() }

        assertEquals(EstadoPapel.SinPapel, leido)
        assertEquals(listOf("abrir", "papel", "cerrar"), bitacora)
        assertEquals(1, impresora.aperturas)
        assertEquals(1, impresora.consultas)
        assertEquals(0, impresora.impresiones.size)
    }

    @Test
    @DisplayName("029/RF-09: con el Bluetooth apagado la prueba pide encender la impresora y el Bluetooth")
    fun bluetoothApagado() = runTest {
        val impresora = ImpresoraFalsa().apply { fallaAlAbrir = ErrorImpresora.BluetoothApagado() }
        val preferencias = AlmacenPreferenciasEnMemoria(ImpresoraEmparejada("Térmica", "00:11"))

        val resultado = ServicioImpresoras(impresora, preferencias).imprimirPrueba()

        assertEquals("Bluetooth apagado", ErrorImpresora.BluetoothApagado().motivo)
        assertEquals(ResultadoPrueba.Fallo("Enciende la impresora y el Bluetooth"), resultado)
        assertEquals(1, impresora.aperturas)
        assertEquals(0, impresora.intentos)
    }
}
