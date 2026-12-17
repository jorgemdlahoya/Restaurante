package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.ConexionHubFalsa
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.toList
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@OptIn(ExperimentalCoroutinesApi::class)
class ClienteTiempoRealTest {
    private val vinculacion = Vinculacion("https://srv", "la-esquina", "centro", "SECRETO-43")
    private val almacen = AlmacenVinculacionEnMemoria(vinculacion)
    private val sesion = SesionVinculacion(almacen)
    private val hub = ConexionHubFalsa()
    private val registro = object : Registro {
        val mensajes = mutableListOf<String>()
        override fun info(mensaje: String) { mensajes += mensaje }
        override fun error(mensaje: String, causa: Throwable?) { mensajes += mensaje }
    }

    /** Espera de prueba que anota y, opcionalmente, ejecuta algo tras la n-ésima espera. */
    private class EsperaAnotada(var alEsperar: (Int) -> Unit = {}) : Espera {
        val esperas = mutableListOf<Long>()
        override suspend fun esperar(milisegundos: Long) {
            esperas += milisegundos
            alEsperar(esperas.size)
        }
    }

    @Test
    @DisplayName("028/RF-17: reconecta con espera 1, 2, 4, 8, 16 y 30 s y se detiene al desvincular")
    fun esperasDeReconexion() = runTest(UnconfinedTestDispatcher()) {
        repeat(7) { hub.fallos += RuntimeException("sin red") }
        val espera = EsperaAnotada()
        val cliente = ClienteTiempoReal(hub, espera, registro, sesion)
        val estadosAlEsperar = mutableListOf<EstadoConexion>()
        val anotar = espera.alEsperar
        espera.alEsperar = { n -> estadosAlEsperar += cliente.estado.value; anotar(n) }
        assertEquals(EstadoConexion.SinConexion, cliente.estado.value)

        cliente.iniciar(backgroundScope)

        assertEquals(listOf(1000L, 2000L, 4000L, 8000L, 16000L, 30000L, 30000L), espera.esperas)
        assertEquals(8, hub.intentos)
        assertEquals(List(7) { EstadoConexion.Reconectando }, estadosAlEsperar)
        assertEquals(EstadoConexion.Conectado, cliente.estado.value)
    }

    @Test
    @DisplayName("028/RF-17: reconecta con espera 1, 2, 4, 8, 16 y 30 s y se detiene al desvincular")
    fun sinMasIntentosTrasDesvincular() = runTest(UnconfinedTestDispatcher()) {
        repeat(50) { hub.fallos += RuntimeException("sin red") }
        val espera = EsperaAnotada { n -> if (n == 3) sesion.desvincular() }
        val cliente = ClienteTiempoReal(hub, espera, registro, sesion)

        cliente.iniciar(backgroundScope)

        assertEquals(listOf(1000L, 2000L, 4000L), espera.esperas)
        assertEquals(3, hub.intentos)
        assertEquals(EstadoConexion.SinConexion, cliente.estado.value)
    }

    @Test
    @DisplayName("028/RF-17: reconecta con espera 1, 2, 4, 8, 16 y 30 s y se detiene al desvincular")
    fun reiniciaLaEsperaTrasConectar() = runTest(UnconfinedTestDispatcher()) {
        hub.fallos += RuntimeException("a")
        hub.fallos += RuntimeException("b")
        val espera = EsperaAnotada()
        val cliente = ClienteTiempoReal(hub, espera, registro, sesion)
        cliente.iniciar(backgroundScope)
        assertEquals(listOf(1000L, 2000L), espera.esperas)

        hub.fallos += RuntimeException("c")
        hub.simularCaida()

        assertEquals(EstadoConexion.Conectado, cliente.estado.value)
        // Tras la caída la espera vuelve a empezar en 1000; el fallo "c" hace que la siguiente sea 2000.
        assertEquals(listOf(1000L, 2000L, 1000L, 2000L), espera.esperas)
    }

    @Test
    @DisplayName("028/RF-17: reconecta con espera 1, 2, 4, 8, 16 y 30 s y se detiene al desvincular")
    fun detenerCierraYNoReintenta() = runTest(UnconfinedTestDispatcher()) {
        val espera = EsperaAnotada()
        val cliente = ClienteTiempoReal(hub, espera, registro, sesion)
        cliente.iniciar(backgroundScope)
        assertEquals(EstadoConexion.Conectado, cliente.estado.value)

        cliente.detener()
        hub.simularCaida()

        assertEquals(EstadoConexion.SinConexion, cliente.estado.value)
        assertEquals(1, hub.cierres)
        assertEquals(1, hub.intentos)
        assertEquals(emptyList<Long>(), espera.esperas)
    }

    @Test
    @DisplayName("028/RF-17: un 401 al conectar el hub invalida la vinculación y no reintenta")
    fun noAutorizadoInvalida() = runTest(UnconfinedTestDispatcher()) {
        hub.fallos += ErrorApi.NoAutorizado()
        val espera = EsperaAnotada()
        val cliente = ClienteTiempoReal(hub, espera, registro, sesion)

        cliente.iniciar(backgroundScope)

        assertNull(sesion.actual.value)
        assertNull(almacen.leer())
        assertEquals(1, hub.intentos)
        assertEquals(emptyList<Long>(), espera.esperas)
        assertEquals(EstadoConexion.SinConexion, cliente.estado.value)
    }

    @Test
    @DisplayName("028/RF-09: un NuevoPedidoGuardado emite un aviso")
    fun avisosPorPedido() = runTest(UnconfinedTestDispatcher()) {
        val cliente = ClienteTiempoReal(hub, EsperaAnotada(), registro, sesion)
        var avisos = 0
        backgroundScope.launch { cliente.avisos.collect { avisos++ } }
        cliente.iniciar(backgroundScope)

        hub.emitirNuevoPedido()
        hub.emitirNuevoPedido()

        assertEquals(2, avisos)
    }

    @Test
    @DisplayName("028/RF-17: los fallos del hub no escriben el código en los registros")
    fun codigoFueraDeRegistros() = runTest(UnconfinedTestDispatcher()) {
        hub.fallos += RuntimeException("falló con SECRETO-43")
        val cliente = ClienteTiempoReal(hub, EsperaAnotada(), registro, sesion)
        cliente.iniciar(backgroundScope)

        assertEquals(false, registro.mensajes.any { it.contains("SECRETO-43") })
    }
}
