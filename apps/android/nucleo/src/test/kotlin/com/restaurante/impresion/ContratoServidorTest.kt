package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import kotlinx.coroutines.test.runTest
import okhttp3.OkHttpClient
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

/** JSON literal con la forma real de `TrabajoImpresionDto` y `TrabajoReclamadoDto` del servidor. */
class ContratoServidorTest {
    private val servidor = MockWebServer()

    @AfterEach
    fun cerrar() {
        runCatching { servidor.shutdown() }
    }

    private fun api(): ClienteImpresionApi {
        servidor.start()
        val v = Vinculacion(servidor.url("/").toString().trimEnd('/'), "la-esquina", "centro", "SECRETO-10")
        return ClienteImpresionApi(SesionVinculacion(AlmacenVinculacionEnMemoria(v)), OkHttpClient())
    }

    @Test
    @DisplayName("028/RF-10: la lista de trabajos del servidor real (numeroOrden numérico, GUID, estados por nombre) se decodifica")
    fun listaContractual() = runTest {
        servidor.enqueue(
            MockResponse().setBody(
                "[{\"id\":\"3f2504e0-4f89-11d3-9a0c-0305e82c3301\",\"pedidoId\":\"7c9e6679-7425-40de-944b-e07fc1f90ae7\"," +
                    "\"numeroOrden\":42,\"estacion\":\"Cocina\",\"estado\":\"Pendiente\",\"intentos\":0}," +
                    "{\"id\":\"9b2d6b0e-4f89-11d3-9a0c-0305e82c3302\",\"pedidoId\":\"7c9e6679-7425-40de-944b-e07fc1f90ae7\"," +
                    "\"numeroOrden\":43,\"estacion\":\"Barra\",\"estado\":\"Fallido\",\"intentos\":2}]",
            ),
        )

        val lista = api().listarTrabajos()

        assertEquals(2, lista.size)
        assertEquals(42, lista[0].numeroOrden)
        assertEquals("Cocina", lista[0].estacion)
        assertEquals("Pendiente", lista[0].estado)
        assertEquals(43, lista[1].numeroOrden)
        assertEquals("Fallido", lista[1].estado)
        assertEquals(2, lista[1].intentos)
    }

    @Test
    @DisplayName("028/RF-10: el reclamo del servidor real (campos del trabajo más ticket en base64) se decodifica")
    fun reclamoContractual() = runTest {
        servidor.enqueue(
            MockResponse().setBody(
                "{\"id\":\"3f2504e0-4f89-11d3-9a0c-0305e82c3301\",\"pedidoId\":\"7c9e6679-7425-40de-944b-e07fc1f90ae7\"," +
                    "\"numeroOrden\":42,\"estacion\":\"Cocina\",\"estado\":\"Enviado\",\"intentos\":1," +
                    "\"ticket\":\"G0BBCh1WQgM=\"}",
            ),
        )

        val r = api().reclamar("3f2504e0-4f89-11d3-9a0c-0305e82c3301")

        assertEquals(42, r.trabajo.numeroOrden)
        assertEquals("Enviado", r.trabajo.estado)
        assertArrayEquals(byteArrayOf(0x1B, 0x40, 0x41, 0x0A, 0x1D, 0x56, 0x42, 0x03), r.ticket)
    }
}
