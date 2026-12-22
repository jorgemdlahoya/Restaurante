package com.restaurante.impresion

import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@OptIn(ExperimentalCoroutinesApi::class)
class PoliticaAlarmaTest {

    /** La política observa flujos sueltos y vive en `backgroundScope`, con tiempo virtual. */
    private class Montaje(private val test: TestScope, conexionInicial: EstadoConexion) {
        val retenidos = MutableStateFlow(0)
        val disponibilidad = MutableStateFlow<DisponibilidadImpresora>(DisponibilidadImpresora.Lista)
        val fallos = MutableStateFlow<List<FilaFallo>>(emptyList())
        val conexion = MutableStateFlow(conexionInicial)
        val politica = PoliticaAlarma(retenidos, disponibilidad, fallos, conexion, test.backgroundScope)

        val estado: EstadoAlarma
            get() {
                test.runCurrent()
                return politica.estado.value
            }

        fun avanzar(ms: Long) {
            test.advanceTimeBy(ms)
            test.runCurrent()
        }

        fun retener(n: Int) {
            disponibilidad.value = DisponibilidadImpresora.NoDisponible("Impresora no conectada")
            retenidos.value = n
        }

        fun resolverImpresora() {
            disponibilidad.value = DisponibilidadImpresora.Lista
            retenidos.value = 0
        }
    }

    private fun TestScope.montaje(conexion: EstadoConexion = EstadoConexion.Conectado): Montaje =
        Montaje(this, conexion).also { runCurrent() }

    private fun fallo(id: String) =
        FilaFallo(TrabajoImpresion(id, "pedido-$id", 1, "Cocina", "Fallido", 1), "Impresora no conectada")

    private fun sonando(vararg motivos: String) = EstadoAlarma(activa = true, sonando = true, motivos = motivos.toList())

    private val enCalma = EstadoAlarma(activa = false, sonando = false, motivos = emptyList())

    @Test
    @DisplayName("029/RF-13: suena con retenidos, con trabajos con fallo y tras 2 min sin conexión, pero no antes")
    fun `suena con retenidos, con fallos y tras dos minutos sin conexion`() = runTest {
        val retenidos = montaje()
        assertEquals(enCalma, retenidos.estado)
        retenidos.retener(2)
        assertEquals(sonando("Impresora no disponible: 2 tickets retenidos"), retenidos.estado)

        val conFallo = montaje()
        conFallo.fallos.value = listOf(fallo("a"))
        assertEquals(sonando("1 ticket con fallo"), conFallo.estado)

        val desconectada = montaje(EstadoConexion.Reconectando)
        desconectada.avanzar(119_999)
        assertEquals(enCalma, desconectada.estado)
        desconectada.avanzar(1)
        assertEquals(sonando("Sin conexión con el servidor"), desconectada.estado)
    }

    @Test
    @DisplayName("029/RF-13: una desconexión que se recupera a los 90 s no suena y el contador empieza de nuevo")
    fun `una desconexion breve no suena`() = runTest {
        val m = montaje(EstadoConexion.Reconectando)
        m.avanzar(90_000)
        m.conexion.value = EstadoConexion.Conectado
        m.avanzar(600_000)
        assertEquals(enCalma, m.estado)

        m.conexion.value = EstadoConexion.SinConexion
        m.avanzar(119_999)
        assertEquals(enCalma, m.estado)
        m.avanzar(1)
        assertEquals(sonando("Sin conexión con el servidor"), m.estado)
    }

    @Test
    @DisplayName("029/RF-13: alternar entre «Reconectando» y «Sin conexión» no reinicia los 2 minutos")
    fun `cambiar entre estados sin conexion no reinicia el contador`() = runTest {
        val m = montaje(EstadoConexion.Reconectando)
        m.avanzar(60_000)
        m.conexion.value = EstadoConexion.SinConexion
        m.avanzar(60_000)
        assertEquals(sonando("Sin conexión con el servidor"), m.estado)
    }

    @Test
    @DisplayName("029/RF-13: los motivos van en orden y distinguen «sin papel»")
    fun `los motivos van en orden`() = runTest {
        val m = montaje(EstadoConexion.SinConexion)
        m.disponibilidad.value = DisponibilidadImpresora.SinPapel
        m.retenidos.value = 1
        m.fallos.value = listOf(fallo("a"), fallo("b"))
        m.avanzar(120_000)
        assertEquals(
            sonando("Impresora sin papel: 1 ticket retenido", "2 tickets con fallo", "Sin conexión con el servidor"),
            m.estado,
        )
    }

    @Test
    @DisplayName("029/RF-14: deja de sonar cuando se resuelven todas las situaciones")
    fun `deja de sonar al resolverse todo`() = runTest {
        val m = montaje(EstadoConexion.SinConexion)
        m.retener(1)
        m.fallos.value = listOf(fallo("a"))
        m.avanzar(120_000)

        m.resolverImpresora()
        assertEquals(sonando("1 ticket con fallo", "Sin conexión con el servidor"), m.estado)
        m.fallos.value = emptyList()
        assertEquals(sonando("Sin conexión con el servidor"), m.estado)
        m.conexion.value = EstadoConexion.Conectado
        assertEquals(enCalma, m.estado)
    }

    @Test
    @DisplayName("029/RF-15: silenciar calla 5 min, mantiene la alerta y vuelve a sonar si sigue el problema")
    fun `silenciar calla cinco minutos`() = runTest {
        val m = montaje()
        m.retener(2)
        runCurrent()
        m.politica.silenciar()

        val silenciada = EstadoAlarma(true, false, listOf("Impresora no disponible: 2 tickets retenidos"))
        assertEquals(silenciada, m.estado)
        m.avanzar(299_999)
        assertEquals(silenciada, m.estado)
        m.avanzar(1)
        assertEquals(sonando("Impresora no disponible: 2 tickets retenidos"), m.estado)
    }

    @Test
    @DisplayName("029/RF-15: volver a silenciar cuenta otros 5 min completos")
    fun `volver a silenciar reinicia la espera`() = runTest {
        val m = montaje()
        m.retener(1)
        m.politica.silenciar()
        m.avanzar(200_000)
        m.politica.silenciar()
        m.avanzar(299_999)
        assertFalse(m.estado.sonando)
        m.avanzar(1)
        assertTrue(m.estado.sonando)
    }

    @Test
    @DisplayName("029/RF-15: si el problema se resuelve se cancela el silencio y uno nuevo suena de inmediato")
    fun `resolver cancela el silencio`() = runTest {
        val m = montaje()
        m.retener(1)
        m.politica.silenciar()
        runCurrent()
        m.resolverImpresora()
        assertEquals(enCalma, m.estado)

        m.fallos.value = listOf(fallo("a"))
        assertEquals(sonando("1 ticket con fallo"), m.estado)
    }

    @Test
    @DisplayName("029/RF-15: silenciar sin alerta no calla el siguiente problema")
    fun `silenciar en calma no tiene efecto`() = runTest {
        val m = montaje()
        m.politica.silenciar()
        runCurrent()
        m.retener(1)
        assertTrue(m.estado.sonando)
    }

    @Test
    @DisplayName("029/RF-16: la impresora no disponible sin trabajos ni fallos no hace sonar la alarma")
    fun `impresora no disponible sin trabajos no suena`() = runTest {
        val m = montaje()
        m.disponibilidad.value = DisponibilidadImpresora.NoDisponible("Bluetooth apagado")
        assertEquals(enCalma, m.estado)
        m.disponibilidad.value = DisponibilidadImpresora.SinPapel
        m.avanzar(600_000)
        assertEquals(enCalma, m.estado)
    }

    @Test
    @DisplayName("029/RF-14: al detener la política la alarma se apaga y deja de observar")
    fun `detener apaga la alarma`() = runTest {
        val m = montaje()
        m.retener(1)
        runCurrent()
        m.politica.detener()
        assertEquals(enCalma, m.estado)

        m.fallos.value = listOf(fallo("a"))
        m.conexion.value = EstadoConexion.SinConexion
        m.politica.silenciar()
        m.avanzar(600_000)
        assertEquals(enCalma, m.estado)
    }
}
