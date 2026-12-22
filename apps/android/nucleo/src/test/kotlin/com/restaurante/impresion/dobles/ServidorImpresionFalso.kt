package com.restaurante.impresion.dobles

import kotlinx.coroutines.channels.Channel
import okhttp3.mockwebserver.Dispatcher
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import okhttp3.mockwebserver.RecordedRequest
import java.util.concurrent.atomic.AtomicInteger

/** Trabajo configurable del servidor falso; `reclamo` es el código HTTP del reclamo. */
class TrabajoFalso(
    val id: String,
    val estacion: String,
    var estado: String = "Pendiente",
    val ticketBase64: String = "",
    val reclamo: Int = 200,
    val mensajeReclamo: String = "",
)

/** Envoltorio de MockWebServer con trabajos configurables; anota reclamos y resultados en la bitácora. */
class ServidorImpresionFalso(
    private val trabajos: List<TrabajoFalso>,
    val bitacora: MutableList<String> = mutableListOf(),
) {
    val servidor = MockWebServer()
    val resultados = mutableListOf<Pair<String, String>>()
    val reclamos = mutableListOf<String>()

    /** Cuántas veces se pidió la lista de trabajos; `listas` emite una señal por cada petición. */
    val listados = AtomicInteger(0)
    val listas = Channel<Unit>(Channel.UNLIMITED)

    /** Códigos HTTP que se devuelven, en orden, a las peticiones de resultado; agotados, responde 200. */
    val respuestasResultado = ArrayDeque<Int>()

    /** Si es `true`, el listado responde 401 (código revocado). */
    @Volatile var revocado = false

    fun iniciar() {
        servidor.dispatcher = object : Dispatcher() {
            override fun dispatch(request: RecordedRequest): MockResponse {
                val ruta = request.path.orEmpty()
                val partes = ruta.trimEnd('/').split('/')
                return when {
                    request.method == "GET" && ruta.endsWith("/impresion/trabajos") -> {
                        listados.incrementAndGet()
                        listas.trySend(Unit)
                        if (revocado) MockResponse().setResponseCode(401) else MockResponse().setBody(listaJson())
                    }
                    request.method == "POST" && partes.last() == "reclamo" -> reclamar(partes[partes.size - 2])
                    request.method == "POST" && partes.last() == "resultado" -> {
                        val id = partes[partes.size - 2]
                        val cuerpo = request.body.readUtf8()
                        resultados += id to cuerpo
                        bitacora += "resultado:$id"
                        // Como el servidor real: un impreso:false deja el trabajo Fallido.
                        if (cuerpo.contains("\"impreso\":false")) trabajos.first { it.id == id }.estado = "Fallido"
                        if (cuerpo.contains("\"impreso\":true")) trabajos.first { it.id == id }.estado = "Impreso"
                        val codigo = respuestasResultado.removeFirstOrNull() ?: 200
                        if (codigo == 200) {
                            MockResponse().setBody(trabajoJson(trabajos.first { it.id == id }, ""))
                        } else {
                            MockResponse().setResponseCode(codigo)
                        }
                    }
                    else -> MockResponse().setResponseCode(404)
                }
            }
        }
        servidor.start()
    }

    fun baseUrl(): String = servidor.url("/").toString().trimEnd('/')

    fun cerrar() {
        runCatching { servidor.shutdown() }
    }

    private fun reclamar(id: String): MockResponse {
        reclamos += id
        bitacora += "reclamo:$id"
        val t = trabajos.first { it.id == id }
        return if (t.reclamo == 200) {
            MockResponse().setBody(trabajoJson(t, ",\"ticket\":\"${t.ticketBase64}\""))
        } else {
            MockResponse().setResponseCode(t.reclamo).setBody(t.mensajeReclamo)
        }
    }

    private fun listaJson() = trabajos.joinToString(",", "[", "]") { trabajoJson(it, "") }

    private fun trabajoJson(t: TrabajoFalso, extra: String) =
        "{\"id\":\"${t.id}\",\"pedidoId\":\"p-${t.id}\",\"numeroOrden\":1,\"estacion\":\"${t.estacion}\"," +
            "\"estado\":\"${t.estado}\",\"intentos\":0$extra}"
}
