package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import kotlinx.coroutines.test.runTest
import okhttp3.OkHttpClient
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertInstanceOf
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.BeforeEach
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.params.ParameterizedTest
import org.junit.jupiter.params.provider.ValueSource

class ServicioVinculacionTest {
    private lateinit var servidor: MockWebServer
    private lateinit var almacen: AlmacenVinculacionEnMemoria
    private lateinit var sesion: SesionVinculacion
    private lateinit var servicio: ServicioVinculacion

    private val http = OkHttpClient()

    @BeforeEach
    fun preparar() {
        servidor = MockWebServer()
        servidor.start()
        almacen = AlmacenVinculacionEnMemoria()
        sesion = SesionVinculacion(almacen)
        servicio = ServicioVinculacion({ s -> ClienteImpresionApi(s, http) }, sesion)
    }

    @AfterEach
    fun cerrar() {
        runCatching { servidor.shutdown() }
    }

    private fun url(): String = servidor.url("/").toString().trimEnd('/')

    @Test
    @DisplayName("028/RF-01: vincula y guarda cuando el servidor responde 200")
    fun vinculaYGuarda() = runTest {
        servidor.enqueue(MockResponse().setResponseCode(200).setBody("[]"))
        val datos = Vinculacion(url(), "la-esquina", "centro", "abc123")

        val resultado = servicio.vincular(datos)

        assertEquals(ResultadoVinculacion.Exito, resultado)
        assertEquals(datos, almacen.leer())
        val peticion = servidor.takeRequest()
        assertEquals("abc123", peticion.getHeader("X-Codigo-Dispositivo"))
        assertEquals("/api/r/la-esquina/s/centro/impresion/trabajos", peticion.path)
    }

    @Test
    @DisplayName("028/RF-01: normaliza espacios y barra final antes de guardar")
    fun normaliza() = runTest {
        // El servidor de pruebas escucha en otra URL; se valida con un cliente falso sobre el candidato normalizado.
        var candidato: Vinculacion? = null
        val servicioFalso = ServicioVinculacion(
            { s ->
                val v = s.actual.value!!
                candidato = v
                val real = SesionVinculacion(AlmacenVinculacionEnMemoria(Vinculacion(url(), v.restaurante, v.sucursal, v.codigo)))
                ClienteImpresionApi(real, http)
            },
            sesion,
        )
        servidor.enqueue(MockResponse().setResponseCode(200).setBody("[]"))

        val resultado = servicioFalso.vincular(Vinculacion(" http://host/ ", " la-esquina ", " centro ", " abc "))

        assertEquals(ResultadoVinculacion.Exito, resultado)
        val esperado = Vinculacion("http://host", "la-esquina", "centro", "abc")
        assertEquals(esperado, candidato)
        assertEquals(esperado, almacen.leer())
    }

    @ParameterizedTest(name = "028/RF-02: rechaza código no ASCII imprimible, caso {0}")
    @ValueSource(strings = ["ab\ncd", "añb", "ab cd", "ab\u0000cd"])
    @DisplayName("028/RF-02: rechaza un código con control, no ASCII o espacios internos sin hacer petición")
    fun rechazaCodigoNoImprimible(codigo: String) = runTest {
        val resultado = servicio.vincular(Vinculacion(url(), "la-esquina", "centro", codigo))

        val rechazada = assertInstanceOf(ResultadoVinculacion.Rechazada::class.java, resultado)
        assertEquals("Código no válido", rechazada.mensaje)
        assertTrue(!rechazada.mensaje.contains(codigo))
        assertEquals(0, servidor.requestCount)
        assertNull(almacen.leer())
    }

    @Test
    @DisplayName("028/RF-02: el cliente no filtra el código en el mensaje de error si lo reciben caracteres inválidos")
    fun clienteNoFiltraCodigo() = runTest {
        val codigo = "secreto\nXYZ"
        val cliente = ClienteImpresionApi(
            SesionVinculacion(AlmacenVinculacionEnMemoria(Vinculacion(url(), "la-esquina", "centro", codigo))),
            http,
        )

        val error = try {
            cliente.listarTrabajos()
            null
        } catch (e: ErrorApi) {
            e
        }

        assertInstanceOf(ErrorApi.NoAutorizado::class.java, error)
        assertTrue(!error!!.message.orEmpty().contains("secreto"))
        assertNull(error.cause)
        assertEquals(0, servidor.requestCount)
    }

    @Test
    @DisplayName("028/RF-04: validar datos nuevos con un 401 no borra la vinculación vigente")
    fun validarConUn401NoBorraLaVigente() = runTest {
        val vigente = Vinculacion(url(), "la-esquina", "centro", "vigente")
        almacen.guardar(vigente)
        val sesionVigente = SesionVinculacion(almacen)
        val servicioVigente = ServicioVinculacion({ s -> ClienteImpresionApi(s, http) }, sesionVigente)
        servidor.enqueue(MockResponse().setResponseCode(401))

        val resultado = servicioVigente.vincular(Vinculacion(url(), "la-esquina", "centro", "equivocado"))

        assertInstanceOf(ResultadoVinculacion.Rechazada::class.java, resultado)
        assertEquals(vigente, almacen.leer())
        assertEquals(vigente, sesionVigente.actual.value)
    }

    @ParameterizedTest(name = "028/RF-02: no guarda, caso {0}")
    @ValueSource(strings = ["vacios", "url-invalida", "401", "404", "sin-red"])
    @DisplayName("028/RF-02: no guarda con datos vacíos, URL inválida, 401, 404 o sin red")
    fun noGuarda(caso: String) = runTest {
        val datos = when (caso) {
            "vacios" -> Vinculacion(url(), "la-esquina", "centro", "   ")
            "url-invalida" -> Vinculacion("ftp://host", "la-esquina", "centro", "abc")
            "401" -> {
                servidor.enqueue(MockResponse().setResponseCode(401))
                Vinculacion(url(), "la-esquina", "centro", "abc")
            }
            "404" -> {
                servidor.enqueue(MockResponse().setResponseCode(404))
                Vinculacion(url(), "la-esquina", "centro", "abc")
            }
            else -> {
                val v = Vinculacion(url(), "la-esquina", "centro", "abc")
                servidor.shutdown()
                v
            }
        }

        val resultado = servicio.vincular(datos)

        val rechazada = assertInstanceOf(ResultadoVinculacion.Rechazada::class.java, resultado)
        assertTrue(rechazada.mensaje.isNotBlank())
        assertNull(almacen.leer())
        if (caso == "vacios" || caso == "url-invalida") {
            assertEquals(0, servidor.requestCount)
        }
    }
}
