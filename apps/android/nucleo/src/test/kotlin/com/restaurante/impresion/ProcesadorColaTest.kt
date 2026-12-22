package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.EsperaInmediata
import com.restaurante.impresion.dobles.ImpresoraFalsa
import com.restaurante.impresion.dobles.ServidorImpresionFalso
import com.restaurante.impresion.dobles.TrabajoFalso
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.test.runTest
import okhttp3.OkHttpClient
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.Base64

class ProcesadorColaTest {
    private var falso: ServidorImpresionFalso? = null

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
    }

    private fun b64(b: ByteArray) = Base64.getEncoder().encodeToString(b)

    private val ticketA = byteArrayOf(0x1B, 0x40, 0x1B, 0x74, 0x13, 0x41, 0x0A, 0x1D, 0x56, 0x42, 0x03)
    private val ticketB = byteArrayOf(0x1B, 0x40, 0x1B, 0x74, 0x13, 0x42, 0x0A, 0x1D, 0x56, 0x42, 0x03)

    private class Montaje(val servidor: ServidorImpresionFalso, val impresora: ImpresoraFalsa, val proc: ProcesadorCola)

    private fun montar(trabajos: List<TrabajoFalso>): Montaje {
        val bitacora = mutableListOf<String>()
        val servidor = ServidorImpresionFalso(trabajos, bitacora)
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val sesion = SesionVinculacion(AlmacenVinculacionEnMemoria(v))
        val api = ClienteImpresionApi(sesion, OkHttpClient())
        val impresora = ImpresoraFalsa(bitacora)
        val registro = object : Registro {
            override fun info(mensaje: String) {}
            override fun error(mensaje: String, causa: Throwable?) {}
        }
        val preferencias = AlmacenPreferenciasEnMemoria(ImpresoraEmparejada("Térmica", "AA:BB"))
        return Montaje(
            servidor,
            impresora,
            ProcesadorCola(api, impresora, registro, EsperaInmediata(), preferencias, CoroutineScope(Job())),
        )
    }

    @Test
    @DisplayName("028/RF-10: reclama, imprime los bytes tal cual e informa impreso true, en orden y uno a uno")
    fun imprimeEnOrdenYUnoAUno() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA)),
                TrabajoFalso("t2", "Cocina", ticketBase64 = b64(ticketB)),
            ),
        )

        m.proc.ciclo()

        assertEquals(2, m.impresora.impresiones.size)
        assertArrayEquals(ticketA, m.impresora.impresiones[0])
        assertArrayEquals(ticketB, m.impresora.impresiones[1])
        assertEquals(listOf("t1" to "{\"impreso\":true}", "t2" to "{\"impreso\":true}"), m.servidor.resultados)
        assertEquals(
            listOf("reclamo:t1", "imprimir", "resultado:t1", "reclamo:t2", "imprimir", "resultado:t2"),
            m.servidor.bitacora.filterNot { it == "abrir" || it == "papel" || it == "cerrar" },
        )
    }

    @Test
    @DisplayName("028/RF-10: procesa Pendiente y Enviado vencido, ignora Fallido")
    fun filtraPorEstado() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", "Pendiente", b64(ticketA)),
                TrabajoFalso("t2", "Cocina", "Fallido", b64(ticketB)),
                TrabajoFalso("t3", "Cocina", "Enviado", b64(ticketB)),
            ),
        )

        m.proc.ciclo()

        assertEquals(listOf("t1", "t3"), m.servidor.reclamos)
        assertEquals(2, m.impresora.impresiones.size)
    }

    @Test
    @DisplayName("028/RF-11: un 409 o un 404 al reclamar se salta sin imprimir ni informar")
    fun saltaConflictoYNoEncontrado() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", reclamo = 409, mensajeReclamo = "El trabajo ya lo tomó otro dispositivo."),
                TrabajoFalso("t2", "Cocina", reclamo = 404),
            ),
        )

        m.proc.ciclo()

        assertEquals(listOf("t1", "t2"), m.servidor.reclamos)
        assertTrue(m.impresora.impresiones.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
    }

    @Test
    @DisplayName("028/RNF-02: el ticket del ejemplo documentado llega a la impresora sin cambios")
    fun ticketSinCambios() = runTest {
        // Constante copiada de la 022: ESC @ ESC t 19 (CP858), "Ñandú á" en CP858 y corte parcial GS V B 3.
        val esperado = byteArrayOf(
            0x1B, 0x40, 0x1B, 0x74, 0x13,
            0xA5.toByte(), 0x61, 0x6E, 0x64, 0x75, 0x20, 0xA0.toByte(), 0x0A,
            0x1D, 0x56, 0x42, 0x03,
        )
        val base64 = "G0AbdBOlYW5kdSCgCh1WQgM="
        assertArrayEquals(esperado, Base64.getDecoder().decode(base64))
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = base64)))

        m.proc.ciclo()

        assertEquals(1, m.impresora.impresiones.size)
        assertArrayEquals(esperado, m.impresora.impresiones[0])
    }

    @Test
    @DisplayName("028/RF-10: con la lista vacía no hace nada")
    fun listaVacia() = runTest {
        val m = montar(emptyList())

        m.proc.ciclo()

        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.impresora.impresiones.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
    }
}
