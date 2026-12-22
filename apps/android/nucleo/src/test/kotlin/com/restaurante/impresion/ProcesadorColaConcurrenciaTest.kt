package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.EsperaInmediata
import com.restaurante.impresion.dobles.ImpresoraFalsa
import com.restaurante.impresion.dobles.ServidorImpresionFalso
import com.restaurante.impresion.dobles.TrabajoFalso
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import okhttp3.OkHttpClient
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.Base64

class ProcesadorColaConcurrenciaTest {
    private var falso: ServidorImpresionFalso? = null

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
    }

    private fun b64(b: ByteArray) = Base64.getEncoder().encodeToString(b)

    private val ticketA = byteArrayOf(0x1B, 0x40, 0x41, 0x0A)
    private val ticketB = byteArrayOf(0x1B, 0x40, 0x42, 0x0A)
    private val termica = ImpresoraEmparejada("Térmica", "AA:BB")

    private class Montaje(
        val servidor: ServidorImpresionFalso,
        val impresora: ImpresoraFalsa,
        val sesion: SesionVinculacion,
        val vinculacion: Vinculacion,
        val preferencias: AlmacenPreferenciasEnMemoria,
        val registrado: MutableList<String>,
        val proc: ProcesadorCola,
    )

    private fun montar(
        trabajos: List<TrabajoFalso>,
        scope: CoroutineScope,
        activa: ImpresoraEmparejada? = termica,
        impresoraPuerto: ((ImpresoraFalsa) -> ImpresoraPuerto)? = null,
    ): Montaje {
        val bitacora = mutableListOf<String>()
        val servidor = ServidorImpresionFalso(trabajos, bitacora)
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val sesion = SesionVinculacion(AlmacenVinculacionEnMemoria(v))
        val api = ClienteImpresionApi(sesion, OkHttpClient())
        val impresora = ImpresoraFalsa(bitacora)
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
        val preferencias = AlmacenPreferenciasEnMemoria(activa)
        val puerto = impresoraPuerto?.invoke(impresora) ?: impresora
        val proc = ProcesadorCola(api, puerto, registro, EsperaInmediata(), preferencias, scope)
        return Montaje(servidor, impresora, sesion, v, preferencias, registrado, proc)
    }

    /** Espera real (no virtual): las peticiones HTTP del servidor falso corren en hilos reales. */
    private suspend fun <T> esperar(bloque: suspend () -> T): T =
        withContext(Dispatchers.Default) { withTimeout(10_000) { bloque() } }

    @Test
    @DisplayName("028/RF-14: dos avisos seguidos no solapan ciclos y se hace una pasada más")
    fun avisosSeguidosNoSolapanYHacenUnaPasadaMas() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))), backgroundScope)
        m.impresora.compuerta = CompletableDeferred()

        m.proc.solicitarCiclo()
        m.impresora.entrada.await() // el primer ciclo está bloqueado imprimiendo t1
        m.proc.solicitarCiclo()
        m.proc.solicitarCiclo()
        m.proc.solicitarCiclo()
        m.impresora.compuerta!!.complete(Unit)

        esperar { repeat(2) { m.servidor.listas.receive() } }

        assertEquals(1, m.impresora.maximoSimultaneas.get())
        assertEquals(2, m.servidor.listados.get()) // las tres solicitudes se conflaron en una pasada más
        assertEquals(listOf("t1"), m.servidor.reclamos) // la segunda lista ya no lo trae pendiente
        assertEquals(1, m.impresora.impresiones.size)
    }

    @Test
    @DisplayName("028/RF-14: un trabajo no se procesa dos veces a la vez")
    fun unTrabajoNoSeProcesaDosVecesALaVez() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))), backgroundScope)
        m.impresora.compuerta = CompletableDeferred()

        val primero = launch { m.proc.ciclo() }
        m.impresora.entrada.await() // t1 en curso: sigue Pendiente en el servidor
        m.proc.ciclo() // la segunda lista trae t1 otra vez: no se vuelve a reclamar
        assertEquals(listOf("t1"), m.servidor.reclamos)
        assertEquals(2, m.servidor.listados.get())

        m.impresora.compuerta!!.complete(Unit)
        primero.join()

        assertEquals(listOf("t1"), m.servidor.reclamos)
        assertEquals(1, m.impresora.impresiones.size)
        assertEquals(1, m.servidor.resultados.size)
    }

    @Test
    @DisplayName("028/RF-14: una excepción inesperada no detiene el procesamiento de la cola")
    fun excepcionInesperadaNoDetieneLaCola() = runTest {
        val intento = CompletableDeferred<Unit>()
        val impreso = CompletableDeferred<ByteArray>()
        var llamadas = 0
        val puertoFallon = object : ImpresoraPuerto {
            override suspend fun abrir(): ConexionImpresora = object : ConexionImpresora {
                override suspend fun consultarPapel() = EstadoPapel.Desconocido

                override suspend fun enviar(bytes: ByteArray) {
                    if (++llamadas == 1) {
                        intento.complete(Unit)
                        throw IllegalStateException("BYTES-DEL-TICKET SECRETO-43")
                    }
                    impreso.complete(bytes)
                }

                override fun close() = Unit
            }

            override fun listarEmparejadas(): List<ImpresoraEmparejada> = emptyList()
        }
        val m = montar(
            listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))),
            backgroundScope,
            impresoraPuerto = { puertoFallon },
        )

        m.proc.solicitarCiclo()
        intento.await()
        m.proc.solicitarCiclo() // el consumidor sigue vivo tras la excepción

        val bytes = esperar { impreso.await() }

        assertTrue(ticketA.contentEquals(bytes))
        assertTrue(m.registrado.any { it.contains("IllegalStateException") })
        assertTrue(m.registrado.none { it.contains("BYTES-DEL-TICKET") || it.contains("SECRETO-43") })
    }

    @Test
    @DisplayName("028/RF-14: tras un 401 y volver a vincular, las nuevas solicitudes se procesan")
    fun tras401YRevincularSeSigueProcesando() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA)),
                TrabajoFalso("t2", "Cocina", ticketBase64 = b64(ticketB)),
            ),
            backgroundScope,
        )
        m.servidor.respuestasResultado.add(401)

        m.proc.solicitarCiclo()
        esperar { m.sesion.eventos.first() } // 401: la sesión se invalidó y el ciclo se cortó

        assertNull(m.sesion.actual.value)
        assertEquals(listOf("t1"), m.servidor.reclamos)

        m.sesion.establecer(m.vinculacion)
        m.proc.solicitarCiclo()
        esperar { m.proc.resultados.first { it.trabajo.id == "t2" } }

        assertEquals(listOf("t1", "t2"), m.servidor.reclamos)
        assertEquals(2, m.impresora.impresiones.size)
    }

    @Test
    @DisplayName("028/RF-15: sin impresora Activa no reclama ningún trabajo y muestra el aviso")
    fun sinActivaNoReclamaYAvisa() = runTest {
        val m = montar(
            listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))),
            backgroundScope,
            activa = null,
        )

        m.proc.ciclo()

        assertEquals("Elige una impresora para imprimir", m.proc.aviso.value)
        assertTrue(m.servidor.reclamos.isEmpty())
        assertEquals(0, m.impresora.intentos)
    }

    @Test
    @DisplayName("028/RF-15: al elegir una impresora el aviso se limpia en el ciclo siguiente")
    fun alElegirImpresoraElAvisoSeLimpia() = runTest {
        val m = montar(
            listOf(TrabajoFalso("t1", "Mostrador", ticketBase64 = b64(ticketA))),
            backgroundScope,
            activa = null,
        )
        m.proc.ciclo()
        assertEquals("Elige una impresora para imprimir", m.proc.aviso.value)

        m.preferencias.guardarActiva(termica)
        m.proc.ciclo()

        assertNull(m.proc.aviso.value)
        assertEquals(listOf("t1"), m.servidor.reclamos)
        assertEquals(1, m.impresora.impresiones.size)
    }
}
