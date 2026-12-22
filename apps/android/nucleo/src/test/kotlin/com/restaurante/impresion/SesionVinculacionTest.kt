package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runTest
import okhttp3.OkHttpClient
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertInstanceOf
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.BeforeEach
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@OptIn(ExperimentalCoroutinesApi::class)
class SesionVinculacionTest {
    private lateinit var servidor: MockWebServer
    private lateinit var almacen: AlmacenVinculacionEnMemoria
    private lateinit var sesion: SesionVinculacion
    private lateinit var cliente: ClienteImpresionApi

    @BeforeEach
    fun preparar() {
        servidor = MockWebServer()
        servidor.start()
        val v = Vinculacion(servidor.url("/").toString().trimEnd('/'), "la-esquina", "centro", "SECRETO-43")
        almacen = AlmacenVinculacionEnMemoria(v)
        sesion = SesionVinculacion(almacen)
        cliente = ClienteImpresionApi(sesion, OkHttpClient())
    }

    @AfterEach
    fun cerrar() {
        runCatching { servidor.shutdown() }
    }

    @Test
    @DisplayName("028/RF-03: desvincular borra la vinculación y detiene la sesión")
    fun desvincular() {
        assertEquals("SECRETO-43", sesion.actual.value?.codigo)

        sesion.desvincular()

        assertNull(almacen.leer())
        assertNull(sesion.actual.value)
    }

    @Test
    @DisplayName("028/RF-03: el código de vinculación no aparece en los registros")
    fun codigoFueraDeRegistros() {
        val mensajes = mutableListOf<String>()
        val destino = object : Registro {
            override fun info(mensaje: String) {
                mensajes += mensaje
            }

            override fun error(mensaje: String, causa: Throwable?) {
                mensajes += mensaje
            }
        }
        val registro = RegistroSeguro(destino) { listOfNotNull(sesion.actual.value?.codigo) }

        registro.info("GET con SECRETO-43")
        registro.error("falló SECRETO-43 y SECRETO-43")

        assertEquals(listOf("GET con ***", "falló *** y ***"), mensajes)
    }

    @Test
    @DisplayName("028/RF-04: un 401 limpia la vinculación y avisa que hay que vincular de nuevo")
    fun noAutorizadoLimpia() = runTest {
        val recibidos = mutableListOf<EventoSesion>()
        backgroundScope.launch(UnconfinedTestDispatcher(testScheduler)) { sesion.eventos.collect { recibidos += it } }
        servidor.enqueue(MockResponse().setResponseCode(401))

        val error = try {
            cliente.listarTrabajos()
            null
        } catch (e: ErrorApi) {
            e
        }

        assertInstanceOf(ErrorApi.NoAutorizado::class.java, error)
        assertNull(almacen.leer())
        assertNull(sesion.actual.value)
        assertEquals(listOf(EventoSesion.Revincular), recibidos)
        assertEquals("Esta impresora ya no está vinculada: vuelve a vincularla", recibidos.single().texto)
    }

    @Test
    @DisplayName("028/RF-04: el aviso de volver a vincular no se pierde si nadie lo está recogiendo")
    fun avisoNoSePierde() = runTest {
        servidor.enqueue(MockResponse().setResponseCode(401))
        runCatching { cliente.listarTrabajos() }

        assertEquals(EventoSesion.Revincular, sesion.eventos.first())
    }

    @Test
    @DisplayName("028/RF-04: un 401 tardío de una vinculación anterior no borra la nueva")
    fun noAutorizadoTardio() = runTest {
        val a = sesion.actual.value!!
        val b = Vinculacion(a.servidor, a.restaurante, a.sucursal, "NUEVO-77")
        sesion.establecer(b)

        sesion.invalidarPorNoAutorizado(a)

        assertEquals(b, sesion.actual.value)
        assertEquals(b, almacen.leer())
        assertNull(withTimeoutOrNull(50) { sesion.eventos.first() })
    }

    @Test
    @DisplayName("028/RF-04: dos invalidaciones de la misma vinculación emiten un solo aviso")
    fun unSoloAviso() = runTest {
        val a = sesion.actual.value!!

        sesion.invalidarPorNoAutorizado(a)
        sesion.invalidarPorNoAutorizado(a)

        assertEquals(EventoSesion.Revincular, sesion.eventos.first())
        assertNull(withTimeoutOrNull(50) { sesion.eventos.first() })
    }

    @Test
    @DisplayName("028/RF-04: un 401 a mitad de un ciclo corta las llamadas siguientes")
    fun noAutorizadoCortaCiclo() = runTest {
        servidor.enqueue(MockResponse().setResponseCode(401))
        servidor.enqueue(MockResponse().setResponseCode(200).setBody("[]"))

        runCatching { cliente.listarTrabajos() }
        val peticionesTras401 = servidor.requestCount

        val error = try {
            cliente.listarTrabajos()
            null
        } catch (e: ErrorApi) {
            e
        }

        assertInstanceOf(ErrorApi.NoAutorizado::class.java, error)
        assertEquals(1, peticionesTras401)
        assertEquals(1, servidor.requestCount)
    }
}
