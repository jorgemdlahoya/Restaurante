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
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.Base64

class ProcesadorColaFallosTest {
    private var falso: ServidorImpresionFalso? = null

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
    }

    private fun b64(b: ByteArray) = Base64.getEncoder().encodeToString(b)

    private val ticketA = byteArrayOf(0x1B, 0x40, 0x1B, 0x74, 0x13, 0x41, 0x0A, 0x1D, 0x56, 0x42, 0x03)
    private val ticketB = byteArrayOf(0x1B, 0x40, 0x1B, 0x74, 0x13, 0x42, 0x0A, 0x1D, 0x56, 0x42, 0x03)

    private class Montaje(
        val servidor: ServidorImpresionFalso,
        val impresora: ImpresoraFalsa,
        val espera: EsperaInmediata,
        val proc: ProcesadorCola,
        val registrado: MutableList<String>,
    )

    private fun montar(trabajos: List<TrabajoFalso>): Montaje {
        val bitacora = mutableListOf<String>()
        val servidor = ServidorImpresionFalso(trabajos, bitacora)
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val sesion = SesionVinculacion(AlmacenVinculacionEnMemoria(v))
        val api = ClienteImpresionApi(sesion, OkHttpClient())
        val impresora = ImpresoraFalsa(bitacora)
        val espera = EsperaInmediata()
        val registrado = mutableListOf<String>()
        val registro = object : Registro {
            override fun info(mensaje: String) {
                registrado += mensaje
            }

            override fun error(mensaje: String, causa: Throwable?) {
                registrado += mensaje
                registrado += causa?.message.orEmpty()
            }
        }
        val preferencias = AlmacenPreferenciasEnMemoria(ImpresoraEmparejada("Térmica", "AA:BB"))
        val proc = ProcesadorCola(api, impresora, registro, espera, preferencias, CoroutineScope(Job()))
        return Montaje(servidor, impresora, espera, proc, registrado)
    }

    @Test
    @DisplayName("028/RF-12: una impresión fallida informa impreso false con motivo y no se reintenta sola")
    fun impresionFallidaSeInformaYNoSeReintenta() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))))
        m.impresora.falla = ErrorImpresora.NoConectada()

        m.proc.ciclo()

        assertEquals(listOf("t1" to "{\"impreso\":false}"), m.servidor.resultados)
        val emitido = m.proc.resultados.replayCache.single()
        assertEquals("t1", emitido.trabajo.id)
        assertFalse(emitido.impreso)
        assertEquals("Impresora no conectada", emitido.motivo)

        m.proc.ciclo() // el servidor ya lo lista Fallido

        assertEquals(listOf("t1"), m.servidor.reclamos)
        assertEquals(1, m.impresora.intentos)
    }

    @Test
    @DisplayName("028/RF-12: un fallo de impresión no corta el ciclo: sigue con el siguiente trabajo")
    fun impresionFallidaContinuaConElSiguiente() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA)),
                TrabajoFalso("t2", "Cocina", ticketBase64 = b64(ticketB)),
            ),
        )
        m.impresora.falla = ErrorImpresora.ErrorEnvio()

        m.proc.ciclo()

        assertEquals(listOf("t1", "t2"), m.servidor.reclamos)
        assertEquals(
            listOf("t1" to "{\"impreso\":false}", "t2" to "{\"impreso\":false}"),
            m.servidor.resultados,
        )
        assertEquals(2, m.proc.resultados.replayCache.size)
    }

    @Test
    @DisplayName("028/RF-12: un ticket con base64 inválido o vacío se informa como fallo sin imprimir")
    fun ticketInvalidoSeInformaSinImprimir() = runTest {
        val invalido = "%%%"
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = ""),
                TrabajoFalso("t2", "Cocina", ticketBase64 = invalido),
                TrabajoFalso("t3", "Cocina", ticketBase64 = b64(ticketB)),
            ),
        )

        m.proc.ciclo()

        assertEquals(1, m.impresora.intentos)
        assertEquals(
            listOf(
                "t1" to "{\"impreso\":false}",
                "t2" to "{\"impreso\":false}",
                "t3" to "{\"impreso\":true}",
            ),
            m.servidor.resultados,
        )
        val emitidos = m.proc.resultados.replayCache
        assertEquals("Ticket inválido", emitidos[0].motivo)
        assertEquals("Ticket inválido", emitidos[1].motivo)
        assertNull(emitidos[2].motivo)
        // Art. 1: ni el contenido del ticket ni el código de vinculación en los registros.
        assertTrue(m.registrado.none { it.contains(invalido) || it.contains("SECRETO-43") })
    }

    @Test
    @DisplayName("028/RF-12: reclamar con base64 inválido lanza TicketInvalido sin contenido ni causa")
    fun reclamarTicketInvalidoNoFiltraContenido() = runTest {
        val servidor = ServidorImpresionFalso(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = "%%%"))).also {
            it.iniciar()
            falso = it
        }
        val sesion = SesionVinculacion(
            AlmacenVinculacionEnMemoria(Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")),
        )
        val api = ClienteImpresionApi(sesion, OkHttpClient())

        val e = runCatching { api.reclamar("t1") }.exceptionOrNull()

        assertTrue(e is ErrorApi.TicketInvalido)
        assertNull(e!!.cause)
        assertFalse(e.message.orEmpty().contains("%%%"))
    }

    @Test
    @DisplayName("028/RF-13: si falla el informe se reintenta sólo el informe, 3 veces, sin reimprimir")
    fun reintentaSoloElInforme() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))))
        m.servidor.respuestasResultado.addAll(listOf(500, 500))

        m.proc.ciclo()

        assertEquals(1, m.impresora.impresiones.size)
        assertEquals(3, m.servidor.resultados.size)
        assertEquals(listOf(1000L, 2000L), m.espera.esperas)
        val emitido = m.proc.resultados.replayCache.single()
        assertTrue(emitido.impreso)
        assertNull(emitido.motivo)
    }

    @Test
    @DisplayName("028/RF-13: si el informe no llega tras 3 intentos se avisa")
    fun informeNoLlegaSeAvisaYContinua() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA)),
                TrabajoFalso("t2", "Cocina", ticketBase64 = b64(ticketB)),
            ),
        )
        m.servidor.respuestasResultado.addAll(listOf(500, 500, 500))

        m.proc.ciclo()

        assertEquals(2, m.impresora.impresiones.size)
        assertEquals(listOf("t1", "t2"), m.servidor.reclamos)
        assertEquals(listOf(1000L, 2000L), m.espera.esperas) // sin espera tras el último fallo
        assertEquals(4, m.servidor.resultados.size) // 3 de t1 + 1 de t2
        val emitidos = m.proc.resultados.replayCache
        assertEquals("t1", emitidos[0].trabajo.id)
        assertEquals("No se pudo informar el resultado", emitidos[0].motivo)
        assertEquals("t2", emitidos[1].trabajo.id)
        assertNull(emitidos[1].motivo)
    }

    @Test
    @DisplayName("028/RF-13: un 409 al informar se da por terminado sin reintentos")
    fun conflictoAlInformarSinReintentos() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))))
        m.servidor.respuestasResultado.add(409)

        m.proc.ciclo()

        assertEquals(1, m.servidor.resultados.size)
        assertTrue(m.espera.esperas.isEmpty())
        assertEquals(1, m.impresora.impresiones.size)
    }

    @Test
    @DisplayName("028/RF-13: un 404 al informar se da por terminado y el ciclo continúa")
    fun noEncontradoAlInformarContinua() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA)),
                TrabajoFalso("t2", "Cocina", ticketBase64 = b64(ticketB)),
            ),
        )
        m.servidor.respuestasResultado.add(404)

        m.proc.ciclo()

        assertEquals(listOf("t1", "t2"), m.servidor.resultados.map { it.first })
        assertTrue(m.espera.esperas.isEmpty())
    }

    @Test
    @DisplayName("028/RF-13: un 401 al informar corta el ciclo")
    fun noAutorizadoAlInformarCortaElCiclo() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA)),
                TrabajoFalso("t2", "Cocina", ticketBase64 = b64(ticketB)),
            ),
        )
        m.servidor.respuestasResultado.add(401)

        val e = runCatching { m.proc.ciclo() }.exceptionOrNull()

        assertTrue(e is ErrorApi.NoAutorizado)
        assertEquals(listOf("t1"), m.servidor.reclamos)
    }

    @Test
    @DisplayName("028/RF-18: los trabajos Fallido no se reimprimen en el ciclo")
    fun fallidosNoSeReimprimen() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", "Fallido", b64(ticketA))))

        m.proc.ciclo()

        assertEquals(0, m.impresora.intentos)
        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
    }
}
