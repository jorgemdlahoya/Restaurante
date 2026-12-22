package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.ImpresoraFalsa
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class ServicioImpresorasTest {
    private val a = ImpresoraEmparejada("Cocina", "AA:BB:CC:DD:EE:01")
    private val b = ImpresoraEmparejada("Barra", "AA:BB:CC:DD:EE:02")

    private fun bytesDe(vararg v: Int) = ByteArray(v.size) { v[it].toByte() }

    @Test
    @DisplayName("028/RF-05: lista las impresoras emparejadas con su nombre")
    fun lista() {
        val impresora = ImpresoraFalsa().apply { emparejadas = listOf(a, b) }
        val r = ServicioImpresoras(impresora, AlmacenPreferenciasEnMemoria()).emparejadas()
        assertEquals(ResultadoLista.Lista(listOf(a, b), null), r)
        assertEquals(listOf("Cocina", "Barra"), (r as ResultadoLista.Lista).impresoras.map { it.nombre })
    }

    @Test
    @DisplayName("028/RF-06: la impresora Activa se guarda, se marca y se recupera")
    fun activa() {
        val impresora = ImpresoraFalsa().apply { emparejadas = listOf(a, b) }
        val prefs = AlmacenPreferenciasEnMemoria()
        ServicioImpresoras(impresora, prefs).elegir(b)
        assertEquals(b, prefs.leerActiva())
        val nuevo = ServicioImpresoras(impresora, prefs).emparejadas()
        assertEquals(ResultadoLista.Lista(listOf(a, b), b), nuevo)
    }

    @Test
    @DisplayName("028/RF-07: imprimir prueba manda los bytes fijos y devuelve Impreso")
    fun pruebaOk() = runTest {
        val impresora = ImpresoraFalsa()
        val prefs = AlmacenPreferenciasEnMemoria(a)
        assertEquals(ResultadoPrueba.Impreso, ServicioImpresoras(impresora, prefs).imprimirPrueba())
        assertEquals(1, impresora.impresiones.size)
        val bytes = impresora.impresiones[0]
        assertTrue(bytes.contentEquals(TicketPrueba.bytes()))
        assertTrue(bytes.copyOfRange(0, 5).contentEquals(bytesDe(0x1B, 0x40, 0x1B, 0x74, 0x13)))
        assertTrue(bytes.copyOfRange(bytes.size - 4, bytes.size).contentEquals(bytesDe(0x1D, 0x56, 0x42, 0x03)))
        assertTrue(bytes.contains(0xA5.toByte()), "falta Ñ (A5)")
        assertTrue(bytes.contains(0xA0.toByte()), "falta á (A0)")
    }

    @Test
    @DisplayName("028/RF-07: si la prueba falla devuelve el motivo")
    fun pruebaFalla() = runTest {
        val impresora = ImpresoraFalsa(falla = ErrorImpresora.ErrorEnvio())
        val r = ServicioImpresoras(impresora, AlmacenPreferenciasEnMemoria(a)).imprimirPrueba()
        assertEquals(ResultadoPrueba.Fallo("Enciende la impresora y el Bluetooth"), r)
    }

    @Test
    @DisplayName("028/RF-08: sin Activa, sin Bluetooth o sin permiso devuelve el mensaje de qué hacer")
    fun mensajes() = runTest {
        val sinActiva = ImpresoraFalsa()
        assertEquals(
            ResultadoPrueba.Fallo("Elige una impresora"),
            ServicioImpresoras(sinActiva, AlmacenPreferenciasEnMemoria()).imprimirPrueba(),
        )
        assertEquals(0, sinActiva.intentos)

        val sinPermiso = ImpresoraFalsa(falla = ErrorImpresora.PermisoDenegado())
        assertEquals(
            ResultadoPrueba.Fallo("Concede el permiso de Bluetooth"),
            ServicioImpresoras(sinPermiso, AlmacenPreferenciasEnMemoria(a)).imprimirPrueba(),
        )

        val apagada = ImpresoraFalsa(falla = ErrorImpresora.NoConectada())
        assertEquals(
            ResultadoPrueba.Fallo("Enciende la impresora y el Bluetooth"),
            ServicioImpresoras(apagada, AlmacenPreferenciasEnMemoria(a)).imprimirPrueba(),
        )

        val listadoSinPermiso = ImpresoraFalsa().apply { fallaListado = ErrorImpresora.PermisoDenegado() }
        assertEquals(
            ResultadoLista.NoDisponible("Concede el permiso de Bluetooth"),
            ServicioImpresoras(listadoSinPermiso, AlmacenPreferenciasEnMemoria()).emparejadas(),
        )
        val listadoApagado = ImpresoraFalsa().apply { fallaListado = ErrorImpresora.NoConectada() }
        assertEquals(
            ResultadoLista.NoDisponible("Enciende la impresora y el Bluetooth"),
            ServicioImpresoras(listadoApagado, AlmacenPreferenciasEnMemoria()).emparejadas(),
        )
    }
}
