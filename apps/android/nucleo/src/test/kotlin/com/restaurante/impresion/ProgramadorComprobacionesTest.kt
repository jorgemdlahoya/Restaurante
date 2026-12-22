package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.EsperaInmediata
import com.restaurante.impresion.dobles.ImpresoraFalsa
import com.restaurante.impresion.dobles.ServidorImpresionFalso
import com.restaurante.impresion.dobles.TrabajoFalso
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import okhttp3.Dispatcher
import okhttp3.OkHttpClient
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.Base64
import java.util.concurrent.AbstractExecutorService
import java.util.concurrent.TimeUnit

@OptIn(ExperimentalCoroutinesApi::class)
class ProgramadorComprobacionesTest {
    private var falso: ServidorImpresionFalso? = null

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
    }

    private val ticket = byteArrayOf(0x1B, 0x40, 0x41, 0x0A)

    /** Ejecuta las peticiones HTTP en el hilo que las pide: así nada escapa al tiempo virtual. */
    private class EnElMismoHilo : AbstractExecutorService() {
        override fun execute(command: Runnable) = command.run()

        override fun shutdown() = Unit

        override fun shutdownNow(): MutableList<Runnable> = mutableListOf()

        override fun isShutdown() = false

        override fun isTerminated() = false

        override fun awaitTermination(timeout: Long, unit: TimeUnit) = true
    }

    private class Montaje(
        val servidor: ServidorImpresionFalso,
        val impresora: ImpresoraFalsa,
        val proc: ProcesadorCola,
        val bitacora: MutableList<String>,
        val registrado: MutableList<String>,
    )

    /** El procesador y el programador viven en `backgroundScope`, con tiempo virtual. */
    private fun TestScope.montar(
        vararg ids: String,
        puerto: ((ImpresoraFalsa) -> ImpresoraPuerto)? = null,
    ): Montaje {
        val bitacora = mutableListOf<String>()
        val trabajos = ids.map {
            // Cada ticket termina en su número, para comprobar el orden de impresión.
            val bytes = ticket + it.removePrefix("t").toByte()
            TrabajoFalso(it, "Cocina", "Pendiente", Base64.getEncoder().encodeToString(bytes))
        }
        val servidor = ServidorImpresionFalso(trabajos, bitacora)
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val http = OkHttpClient.Builder().dispatcher(Dispatcher(EnElMismoHilo())).build()
        val api = ClienteImpresionApi(SesionVinculacion(AlmacenVinculacionEnMemoria(v)), http)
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
        val preferencias = AlmacenPreferenciasEnMemoria(ImpresoraEmparejada("Térmica", "AA:BB"))
        val proc = ProcesadorCola(
            api, puerto?.invoke(impresora) ?: impresora, registro, EsperaInmediata(), preferencias, backgroundScope,
        )
        return Montaje(servidor, impresora, proc, bitacora, registrado)
    }

    /** Avanza el tiempo virtual incluyendo lo programado justo al final. */
    private fun TestScope.avanzar(ms: Long) {
        advanceTimeBy(ms)
        runCurrent()
    }

    @Test
    @DisplayName("029/RF-10: con retenidos repite el ciclo cada 10 s y al volver la impresora imprime en orden una sola vez")
    fun reintentaCadaDiezSegundos() = runTest {
        val m = montar("t1", "t2", "t3")
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
        ProgramadorComprobaciones(m.proc).iniciar(backgroundScope)

        m.proc.solicitarCiclo()
        runCurrent()
        assertEquals(3, m.proc.retenidos.value)
        avanzar(9_999)
        assertEquals(1, m.impresora.aperturas)
        avanzar(1)
        assertEquals(2, m.impresora.aperturas)

        m.impresora.fallaAlAbrir = null
        avanzar(10_000)
        assertEquals(listOf("t1", "t2", "t3"), m.servidor.reclamos)
        assertEquals(listOf(1, 2, 3), m.impresora.impresiones.map { it.last().toInt() })
        assertEquals(0, m.proc.retenidos.value)

        avanzar(40_000)
        assertEquals(3, m.impresora.impresiones.size)
    }

    @Test
    @DisplayName("029/RF-10: si aparecen retenidos durante la espera de 60 s, reintenta a los 10 s")
    fun noEsperaLosSesentaSegundosPendientes() = runTest {
        val m = montar("t1")
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
        ProgramadorComprobaciones(m.proc).iniciar(backgroundScope)

        avanzar(30_000)
        m.proc.solicitarCiclo()
        runCurrent()
        assertEquals(1, m.impresora.aperturas)
        avanzar(10_000)

        assertEquals(2, m.impresora.aperturas)
    }

    @Test
    @DisplayName("029/RF-12: sin trabajos comprueba la impresora cada 60 s sin reclamar ni activar la alarma")
    fun compruebaCadaSesentaSegundos() = runTest {
        val m = montar()
        ProgramadorComprobaciones(m.proc).iniciar(backgroundScope)

        avanzar(59_999)
        assertEquals(0, m.impresora.aperturas)
        avanzar(1)
        assertEquals(1, m.impresora.aperturas)
        assertEquals(listOf("abrir", "papel", "cerrar"), m.bitacora)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)

        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
        avanzar(60_000)
        assertEquals(DisponibilidadImpresora.NoDisponible("Impresora no conectada"), m.proc.disponibilidad.value)
        assertEquals(0, m.proc.retenidos.value)

        m.impresora.fallaAlAbrir = null
        m.impresora.papel = EstadoPapel.SinPapel
        avanzar(60_000)
        assertEquals(DisponibilidadImpresora.SinPapel, m.proc.disponibilidad.value)
        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
        assertEquals(0, m.servidor.listados.get())
    }

    @Test
    @DisplayName("029/RF-12: la comprobación no se cruza con una impresión en curso")
    fun noSeCruzaConUnaImpresion() = runTest {
        val m = montar("t1")
        m.impresora.compuerta = CompletableDeferred()
        launch { m.proc.ciclo() }
        runCurrent()
        launch { m.proc.comprobarImpresora() }
        runCurrent()
        assertEquals(1, m.impresora.aperturas)

        m.impresora.compuerta!!.complete(Unit)
        runCurrent()

        assertEquals(
            listOf("abrir", "papel", "reclamo:t1", "imprimir", "resultado:t1", "cerrar", "abrir", "papel", "cerrar"),
            m.bitacora,
        )
        assertEquals(1, m.impresora.maximoSimultaneas.get())
    }

    @Test
    @DisplayName("029/RF-12: un error inesperado al comprobar no detiene el bucle y se registra sólo su clase")
    fun errorInesperadoNoDetieneElBucle() = runTest {
        var llamadas = 0
        val m = montar(
            puerto = { falsa ->
                object : ImpresoraPuerto by falsa {
                    override suspend fun abrir(): ConexionImpresora {
                        if (++llamadas == 1) throw IllegalStateException("SECRETO-43")
                        return falsa.abrir()
                    }
                }
            },
        )
        ProgramadorComprobaciones(m.proc).iniciar(backgroundScope)

        avanzar(120_000)

        assertEquals(2, llamadas)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)
        assertTrue(m.registrado.any { it.contains("IllegalStateException") })
        assertTrue(m.registrado.none { it.contains("SECRETO-43") })
    }
}
