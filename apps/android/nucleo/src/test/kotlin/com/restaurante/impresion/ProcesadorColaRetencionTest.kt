package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.EsperaInmediata
import com.restaurante.impresion.dobles.ImpresoraFalsa
import com.restaurante.impresion.dobles.ServidorImpresionFalso
import com.restaurante.impresion.dobles.TrabajoFalso
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runTest
import okhttp3.OkHttpClient
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.Base64

class ProcesadorColaRetencionTest {
    private var falso: ServidorImpresionFalso? = null

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
    }

    private val ticket = byteArrayOf(0x1B, 0x40, 0x41, 0x0A)

    private class Montaje(
        val servidor: ServidorImpresionFalso,
        val impresora: ImpresoraFalsa,
        val proc: ProcesadorCola,
        val bitacora: MutableList<String>,
        val preferencias: PreferenciasBorrables,
    )

    private class PreferenciasBorrables(var activa: ImpresoraEmparejada?) : AlmacenPreferencias {
        override fun leerActiva() = activa

        override fun guardarActiva(i: ImpresoraEmparejada) {
            activa = i
        }
    }

    private fun trabajo(id: String, estado: String = "Pendiente") =
        TrabajoFalso(id, "Cocina", estado, Base64.getEncoder().encodeToString(ticket))

    private fun montar(vararg trabajos: TrabajoFalso): Montaje {
        val bitacora = mutableListOf<String>()
        val servidor = ServidorImpresionFalso(trabajos.toList(), bitacora)
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val api = ClienteImpresionApi(SesionVinculacion(AlmacenVinculacionEnMemoria(v)), OkHttpClient())
        val impresora = ImpresoraFalsa(bitacora)
        val registro = object : Registro {
            override fun info(mensaje: String) = Unit

            override fun error(mensaje: String, causa: Throwable?) = Unit
        }
        val preferencias = PreferenciasBorrables(ImpresoraEmparejada("Térmica", "AA:BB"))
        val proc = ProcesadorCola(api, impresora, registro, EsperaInmediata(), preferencias, CoroutineScope(Job()))
        return Montaje(servidor, impresora, proc, bitacora, preferencias)
    }

    @OptIn(ExperimentalCoroutinesApi::class)
    private fun TestScope.recogerFallosEnvio(proc: ProcesadorCola): List<String> {
        val motivos = mutableListOf<String>()
        backgroundScope.launch(UnconfinedTestDispatcher(testScheduler)) { proc.fallosEnvio.collect { motivos += it } }
        return motivos
    }

    @Test
    @DisplayName("029/RF-08: si la impresora no abre no reclama ningún trabajo y los cuenta como retenidos")
    fun sinImpresoraRetieneTodos() = runTest {
        val m = montar(trabajo("t1"), trabajo("t2"), trabajo("t3"))
        assertEquals(DisponibilidadImpresora.SinComprobar, m.proc.disponibilidad.value)
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()

        m.proc.ciclo()

        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
        assertEquals(3, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.NoDisponible("Impresora no conectada"), m.proc.disponibilidad.value)
        assertTrue(m.proc.fallos.value.isEmpty())

        m.impresora.fallaAlAbrir = null
        m.proc.ciclo()

        assertEquals(listOf("t1", "t2", "t3"), m.servidor.reclamos)
        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-08: sin trabajos pendientes el ciclo no abre la impresora")
    fun sinPendientesNoAbre() = runTest {
        val m = montar(trabajo("t1", "Fallido"))

        m.proc.ciclo()

        assertEquals(0, m.impresora.aperturas)
        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.SinComprobar, m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-09: sin papel no reclama ese ni los siguientes; sin respuesta imprime igual")
    fun sinPapelRetieneYDesconocidoImprime() = runTest {
        val m = montar(trabajo("t1"), trabajo("t2"))
        m.impresora.papel = EstadoPapel.SinPapel

        m.proc.ciclo()

        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
        assertEquals(2, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.SinPapel, m.proc.disponibilidad.value)

        m.bitacora.clear()
        m.impresora.papel = EstadoPapel.Desconocido
        m.proc.ciclo()

        assertEquals(
            listOf(
                "abrir",
                "papel", "reclamo:t1", "imprimir", "resultado:t1",
                "papel", "reclamo:t2", "imprimir", "resultado:t2",
                "cerrar",
            ),
            m.bitacora,
        )
        assertEquals(2, m.impresora.impresiones.size)
        assertTrue(m.impresora.impresiones.all { it.contentEquals(ticket) })
        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-11: un fallo de envío informa impreso false y vuelve a comprobar la impresora antes del siguiente")
    fun caidaAMitadDelCiclo() = runTest {
        val m = montar(trabajo("t1"), trabajo("t2"), trabajo("t3"), trabajo("t4"))
        val envios = recogerFallosEnvio(m.proc)
        m.impresora.alEnviar = { intento ->
            if (intento == 3) {
                m.impresora.falla = ErrorImpresora.ErrorEnvio()
                m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
            }
        }

        m.proc.ciclo()

        assertEquals(listOf("t1", "t2", "t3"), m.servidor.reclamos)
        assertEquals(
            listOf("t1" to "{\"impreso\":true}", "t2" to "{\"impreso\":true}", "t3" to "{\"impreso\":false}"),
            m.servidor.resultados,
        )
        assertEquals(listOf("t3"), m.proc.fallos.value.map { it.trabajo.id })
        assertEquals(listOf("Error al enviar a la impresora"), envios)
        assertEquals(1, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.NoDisponible("Impresora no conectada"), m.proc.disponibilidad.value)
        assertEquals(2, m.impresora.aperturas)
    }

    @Test
    @DisplayName("029/RF-11: tras un fallo de envío, si la impresora vuelve a abrir el ciclo sigue con el siguiente")
    fun falloDeEnvioReabreYSigue() = runTest {
        val m = montar(trabajo("t1"), trabajo("t2"))
        m.impresora.alEnviar = { intento ->
            m.impresora.falla = if (intento == 1) ErrorImpresora.ErrorEnvio() else null
        }

        m.proc.ciclo()

        assertEquals(
            listOf(
                "abrir", "papel", "reclamo:t1", "resultado:t1", "cerrar",
                "abrir", "papel", "reclamo:t2", "imprimir", "resultado:t2", "cerrar",
            ),
            m.bitacora,
        )
        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-08: si la consulta de papel falla no reclama y retiene los trabajos")
    fun consultaDePapelFallidaRetiene() = runTest {
        val m = montar(trabajo("t1"), trabajo("t2"))
        m.impresora.fallaAlConsultar = ErrorImpresora.NoConectada()

        m.proc.ciclo()

        assertTrue(m.servidor.reclamos.isEmpty())
        assertEquals(2, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.NoDisponible("Impresora no conectada"), m.proc.disponibilidad.value)
        assertEquals("cerrar", m.bitacora.last())
    }

    @Test
    @DisplayName("029/RF-08: reintentar con la impresora apagada no reclama ni informa")
    fun reintentarConImpresoraApagada() = runTest {
        val m = montar(trabajo("t1", "Fallido"))
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()

        m.proc.reintentar("t1")

        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
        val fila = m.proc.fallos.value.single()
        assertEquals("t1", fila.trabajo.id)
        assertEquals("Impresora no conectada", fila.motivo)
        assertEquals(DisponibilidadImpresora.NoDisponible("Impresora no conectada"), m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-09: reintentar todos sin papel no reclama ni informa y anota el motivo en cada fila")
    fun reintentarTodosSinPapel() = runTest {
        val m = montar(trabajo("t1", "Fallido"), trabajo("t2", "Fallido"))
        m.impresora.papel = EstadoPapel.SinPapel

        m.proc.reintentarTodos()

        assertTrue(m.servidor.reclamos.isEmpty())
        assertTrue(m.servidor.resultados.isEmpty())
        assertEquals(listOf("Impresora sin papel", "Impresora sin papel"), m.proc.fallos.value.map { it.motivo })
        assertEquals(DisponibilidadImpresora.SinPapel, m.proc.disponibilidad.value)

        m.impresora.papel = EstadoPapel.ConPapel
        m.proc.reintentarTodos()

        assertEquals(listOf("t1", "t2"), m.servidor.reclamos)
        assertTrue(m.proc.fallos.value.isEmpty())
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-10: con la impresora lista no hay retenidos mientras se imprime el lote")
    fun loteSanoNoCuentaRetenidos() = runTest {
        val m = montar(trabajo("t1"), trabajo("t2"), trabajo("t3"))
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
        m.proc.ciclo()
        assertEquals(3, m.proc.retenidos.value)

        m.impresora.fallaAlAbrir = null
        val segundo = CompletableDeferred<Unit>()
        val compuerta = CompletableDeferred<Unit>()
        m.impresora.alEnviar = { intento ->
            if (intento == 2) {
                m.impresora.compuerta = compuerta
                segundo.complete(Unit)
            }
        }
        val ciclo = launch { m.proc.ciclo() }
        segundo.await()

        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)

        compuerta.complete(Unit)
        ciclo.join()
        assertEquals(0, m.proc.retenidos.value)
    }

    @Test
    @DisplayName("029/RF-10: un error de red a mitad de un lote sano no cuenta retenidos")
    fun errorDeRedAMitadNoRetiene() = runTest {
        val cortado = TrabajoFalso("t2", "Cocina", "Pendiente", Base64.getEncoder().encodeToString(ticket), reclamo = 500)
        val m = montar(trabajo("t1"), cortado, trabajo("t3"))

        assertThrows(ErrorApi.ErrorRed::class.java) { runBlocking { m.proc.ciclo() } }

        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.Lista, m.proc.disponibilidad.value)
    }

    @Test
    @DisplayName("029/RF-08: sin impresora Activa el ciclo no deja retenidos ni disponibilidad anteriores")
    fun sinActivaReiniciaRetenidosYDisponibilidad() = runTest {
        val m = montar(trabajo("t1"))
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()
        m.proc.ciclo()
        assertEquals(1, m.proc.retenidos.value)

        m.preferencias.activa = null
        m.proc.ciclo()

        assertEquals(0, m.proc.retenidos.value)
        assertEquals(DisponibilidadImpresora.SinComprobar, m.proc.disponibilidad.value)
        assertEquals("Elige una impresora para imprimir", m.proc.aviso.value)
    }
}
