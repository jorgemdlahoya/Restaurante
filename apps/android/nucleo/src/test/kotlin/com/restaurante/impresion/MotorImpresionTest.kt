package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenEventosEnMemoria
import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.ConexionHubFalsa
import com.restaurante.impresion.dobles.EsperaInmediata
import com.restaurante.impresion.dobles.ImpresoraFalsa
import com.restaurante.impresion.dobles.ServidorImpresionFalso
import com.restaurante.impresion.dobles.TrabajoFalso
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import okhttp3.Dispatcher
import okhttp3.OkHttpClient
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.Clock
import java.time.Instant
import java.time.ZoneOffset
import java.util.Base64
import java.util.concurrent.AbstractExecutorService
import java.util.concurrent.TimeUnit

@OptIn(ExperimentalCoroutinesApi::class)
class MotorImpresionTest {
    private var falso: ServidorImpresionFalso? = null

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
    }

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
        private val test: TestScope,
        val servidor: ServidorImpresionFalso,
        val vinculacion: Vinculacion,
        val sesion: SesionVinculacion,
        val hub: ConexionHubFalsa,
        val impresora: ImpresoraFalsa,
        val proc: ProcesadorCola,
        val registroFallos: RegistroFallos,
        val motor: MotorImpresion,
    ) {
        val listados get() = servidor.listados.get()

        fun correr() = test.runCurrent()

        fun avanzar(ms: Long) {
            test.advanceTimeBy(ms)
            test.runCurrent()
        }

        /** Arranca con la impresora apagada y un trabajo pendiente: queda retenido y suena la alarma. */
        fun arrancarConAlarma() {
            impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
            motor.iniciar()
            correr()
            assertTrue(motor.alarma.value.sonando)
        }
    }

    private val enCalma = EstadoAlarma(activa = false, sonando = false, motivos = emptyList())

    private fun TestScope.montar(vararg ids: String, vinculado: Boolean = true): Montaje {
        val ticket = Base64.getEncoder().encodeToString(byteArrayOf(0x1B, 0x40, 0x41, 0x0A))
        val servidor = ServidorImpresionFalso(ids.map { TrabajoFalso(it, "Cocina", "Pendiente", ticket) })
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val sesion = SesionVinculacion(AlmacenVinculacionEnMemoria(if (vinculado) v else null))
        val http = OkHttpClient.Builder().dispatcher(Dispatcher(EnElMismoHilo())).build()
        val registro = object : Registro {
            override fun info(mensaje: String) = Unit

            override fun error(mensaje: String, causa: Throwable?) = Unit
        }
        val hub = ConexionHubFalsa()
        val impresora = ImpresoraFalsa()
        val preferencias = AlmacenPreferenciasEnMemoria(ImpresoraEmparejada("Térmica", "AA:BB"))
        val proc = ProcesadorCola(
            ClienteImpresionApi(sesion, http), impresora, registro, EsperaInmediata(), preferencias, backgroundScope,
        )
        val cliente = ClienteTiempoReal(hub, EsperaInmediata(), registro, sesion)
        val registroFallos = RegistroFallos(
            AlmacenEventosEnMemoria(), Clock.fixed(Instant.EPOCH, ZoneOffset.UTC), registro,
        )
        val motor = MotorImpresion(sesion, cliente, proc, registroFallos, backgroundScope)
        return Montaje(this, servidor, v, sesion, hub, impresora, proc, registroFallos, motor)
    }

    @Test
    @DisplayName("029/RF-01: con vinculación el motor arranca el hub y el ciclo, y iniciar dos veces no duplica nada")
    fun arrancaUnaSolaVez() = runTest {
        val m = montar()
        assertFalse(m.motor.activo.value)

        m.motor.iniciar()
        m.motor.iniciar()
        m.correr()

        assertTrue(m.motor.activo.value)
        assertEquals(1, m.hub.intentos)
        val antes = m.listados
        assertTrue(antes >= 1)
        m.hub.emitirNuevoPedido()
        m.correr()
        assertEquals(antes + 1, m.listados)
        // Un solo programador: una única comprobación de la impresora a los 60 s.
        val aperturas = m.impresora.aperturas
        m.avanzar(60_000)
        assertEquals(aperturas + 1, m.impresora.aperturas)
    }

    @Test
    @DisplayName("029/RF-03: debe arrancar al encender sólo si hay vinculación guardada")
    fun arrancaAlEncenderSoloConVinculacion() = runTest {
        val m = montar(vinculado = false)
        assertFalse(m.motor.debeArrancarAlEncender())
        m.motor.iniciar()
        m.correr()
        assertFalse(m.motor.activo.value)
        assertEquals(0, m.hub.intentos)

        m.sesion.establecer(m.vinculacion)
        assertTrue(m.motor.debeArrancarAlEncender())
    }

    @Test
    @DisplayName("029/RF-04: desvincular deja el motor inactivo y apaga la alarma")
    fun desvincularLoDetieneTodo() = runTest {
        val m = montar("t1")
        m.arrancarConAlarma()

        m.sesion.desvincular()
        m.correr()

        assertFalse(m.motor.activo.value)
        assertEquals(enCalma, m.motor.alarma.value)
        assertEquals(1, m.hub.cierres)
        val listados = m.listados
        val aperturas = m.impresora.aperturas
        m.hub.emitirNuevoPedido()
        m.avanzar(300_000)
        assertEquals(listados, m.listados)
        assertEquals(aperturas, m.impresora.aperturas)
        assertEquals(enCalma, m.motor.alarma.value)
        // Desvincular no es una caída del servidor: no se anota.
        assertTrue(m.registroFallos.eventos.value.none { it.tipo == TipoEvento.ConexionPerdida })
    }

    @Test
    @DisplayName("029/RF-04: un 401 al listar los trabajos deja el motor inactivo y apaga la alarma")
    fun un401LoDetieneTodo() = runTest {
        val m = montar("t1")
        m.arrancarConAlarma()

        m.servidor.revocado = true
        m.hub.emitirNuevoPedido()
        m.correr()

        assertFalse(m.motor.activo.value)
        assertEquals(enCalma, m.motor.alarma.value)
        assertEquals(1, m.hub.cierres)
        val aperturas = m.impresora.aperturas
        m.avanzar(300_000)
        assertEquals(aperturas, m.impresora.aperturas)
    }

    @Test
    @DisplayName("029/RF-04: al volver a vincular arranca limpio, sin los retenidos de la vinculación anterior")
    fun vuelveAArrancarLimpio() = runTest {
        val m = montar("t1")
        m.arrancarConAlarma()
        m.sesion.desvincular()
        m.correr()

        // El servidor de la nueva vinculación no responde: el primer ciclo no puede recalcular nada.
        m.sesion.establecer(m.vinculacion.copy(servidor = "http://127.0.0.1:1"))
        m.motor.iniciar()
        m.correr()

        assertTrue(m.motor.activo.value)
        assertEquals(2, m.hub.intentos)
        assertEquals(0, m.proc.retenidos.value)
        assertTrue(m.proc.fallos.value.isEmpty())
        assertEquals(enCalma, m.motor.alarma.value)
    }

    @Test
    @DisplayName("029/RF-17: al volver a vincular la disponibilidad empieza en «Sin comprobar» y no se anota un evento viejo")
    fun vuelveAVincularSinEventoViejo() = runTest {
        val m = montar("t1")
        m.arrancarConAlarma()
        m.sesion.desvincular()
        m.correr()
        val anotados = m.registroFallos.eventos.value
        assertEquals(listOf(TipoEvento.ImpresoraNoDisponible), anotados.map { it.tipo })

        // El servidor de la nueva vinculación no responde: ningún ciclo llega a abrir la impresora.
        m.sesion.establecer(m.vinculacion.copy(servidor = "http://127.0.0.1:1"))
        m.motor.iniciar()
        m.correr()

        assertEquals(DisponibilidadImpresora.SinComprobar, m.proc.disponibilidad.value)
        assertEquals(anotados, m.registroFallos.eventos.value)
    }

    @Test
    @DisplayName("029/RF-01: iniciar mientras se cierra el hub anterior espera a que termine y no cierra el nuevo")
    fun iniciarDuranteUnaParada() = runTest {
        val m = montar()
        m.motor.iniciar()
        m.correr()
        val compuerta = CompletableDeferred<Unit>()
        m.hub.compuertaCierre = compuerta
        m.sesion.desvincular()
        m.correr()

        m.sesion.establecer(m.vinculacion)
        m.motor.iniciar()
        m.correr()
        assertTrue(m.motor.activo.value)
        assertEquals(1, m.hub.intentos)

        compuerta.complete(Unit)
        m.correr()

        assertEquals(2, m.hub.intentos)
        assertEquals(1, m.hub.cierres)
        assertTrue(m.motor.activo.value)
        assertTrue(m.registroFallos.eventos.value.none { it.tipo == TipoEvento.ConexionPerdida })
    }

    @Test
    @DisplayName("029/RF-15: silenciar calla la alarma del motor sin quitar la alerta")
    fun silenciarLaAlarma() = runTest {
        val m = montar("t1")
        m.motor.silenciar()
        m.arrancarConAlarma()

        m.motor.silenciar()
        m.correr()

        assertTrue(m.motor.alarma.value.activa)
        assertFalse(m.motor.alarma.value.sonando)
    }
}
