package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.ConexionHubFalsa
import com.restaurante.impresion.dobles.EsperaInmediata
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@OptIn(ExperimentalCoroutinesApi::class)
class OrquestadorTest {
    private val vinculacion = Vinculacion("https://srv", "la-esquina", "centro", "SECRETO-43")
    private val hub = ConexionHubFalsa()
    private val registro = object : Registro {
        override fun info(mensaje: String) {}
        override fun error(mensaje: String, causa: Throwable?) {}
    }
    private val procesador = object : SolicitudCiclo {
        var ciclos = 0
        override fun solicitarCiclo() { ciclos++ }
    }

    private fun montar(v: Vinculacion?): Pair<SesionVinculacion, Orquestador> {
        val sesion = SesionVinculacion(AlmacenVinculacionEnMemoria(v))
        val cliente = ClienteTiempoReal(hub, EsperaInmediata(), registro, sesion)
        return sesion to Orquestador(sesion, cliente, procesador)
    }

    @Test
    @DisplayName("028/RF-09: un NuevoPedidoGuardado dispara el ciclo de la cola")
    fun avisoDisparaCiclo() = runTest(UnconfinedTestDispatcher()) {
        val (_, orquestador) = montar(vinculacion)
        orquestador.iniciar(backgroundScope)
        val antes = procesador.ciclos

        hub.emitirNuevoPedido()

        assertEquals(antes + 1, procesador.ciclos)
    }

    @Test
    @DisplayName("028/RF-16: procesa la cola al abrir y en cada conexión del hub")
    fun cicloAlAbrirYAlReconectar() = runTest(UnconfinedTestDispatcher()) {
        val (_, orquestador) = montar(vinculacion)

        orquestador.iniciar(backgroundScope)

        // Uno al abrir y otro al conectar el hub.
        assertEquals(1, hub.intentos)
        assertEquals(2, procesador.ciclos)

        hub.simularCaida()

        assertEquals(2, hub.intentos)
        assertEquals(3, procesador.ciclos)
    }

    @Test
    @DisplayName("028/RF-16: procesa la cola al abrir y en cada conexión del hub")
    fun sinVinculacionNoHaceNada() = runTest(UnconfinedTestDispatcher()) {
        val (sesion, orquestador) = montar(null)

        orquestador.iniciar(backgroundScope)

        assertEquals(0, hub.intentos)
        assertEquals(0, procesador.ciclos)

        // Al vincular después, arranca el hub y pide ciclo.
        sesion.establecer(vinculacion)

        assertEquals(1, hub.intentos)
        assertEquals(2, procesador.ciclos)
    }

    @Test
    @DisplayName("028/RF-17: reconecta con espera 1, 2, 4, 8, 16 y 30 s y se detiene al desvincular")
    fun desvincularDetieneElHub() = runTest(UnconfinedTestDispatcher()) {
        val (sesion, orquestador) = montar(vinculacion)
        orquestador.iniciar(backgroundScope)

        sesion.desvincular()
        hub.simularCaida()

        assertEquals(1, hub.cierres)
        assertEquals(1, hub.intentos)
    }
}
