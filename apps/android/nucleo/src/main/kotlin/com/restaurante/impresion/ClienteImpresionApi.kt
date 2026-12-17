package com.restaurante.impresion

import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.json.Json
import okhttp3.Call
import okhttp3.Callback
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import java.io.IOException
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException

/** Cliente de la cola de impresión del servidor. No registra el código de vinculación. */
class ClienteImpresionApi(
    private val sesion: SesionVinculacion,
    private val http: OkHttpClient,
) {
    private val json = Json { ignoreUnknownKeys = true }

    suspend fun listarTrabajos(): List<TrabajoImpresion> {
        val cuerpo = ejecutar("GET", "impresion/trabajos")
        return try {
            json.decodeFromString(ListSerializer(TrabajoImpresion.serializer()), cuerpo)
        } catch (e: Exception) {
            throw ErrorApi.ErrorRed(e)
        }
    }

    private suspend fun ejecutar(metodo: String, ruta: String): String {
        val v = sesion.actual.value ?: throw ErrorApi.NoAutorizado()
        val base = v.servidor.toHttpUrlOrNull() ?: throw ErrorApi.ErrorRed(null)
        val peticion = try {
            val url = base.newBuilder()
                .addPathSegments("api/r")
                .addPathSegment(v.restaurante)
                .addPathSegment("s")
                .addPathSegment(v.sucursal)
                .addPathSegments(ruta)
                .build()
            Request.Builder()
                .url(url)
                .header("X-Codigo-Dispositivo", v.codigo)
                .method(metodo, null)
                .build()
        } catch (e: IllegalArgumentException) {
            // El mensaje de OkHttp incluye el valor de la cabecera: no se propaga (Art. 1).
            throw ErrorApi.NoAutorizado()
        }
        enviar(peticion).use { r ->
            val texto = try {
                r.body?.string().orEmpty()
            } catch (e: IOException) {
                throw ErrorApi.ErrorRed(e)
            }
            return when {
                r.isSuccessful -> texto
                r.code == 401 -> {
                    sesion.invalidarPorNoAutorizado(v)
                    throw ErrorApi.NoAutorizado()
                }
                r.code == 404 -> throw ErrorApi.NoEncontrado()
                r.code == 409 -> throw ErrorApi.Conflicto(texto)
                else -> throw ErrorApi.ErrorRed(null)
            }
        }
    }

    private suspend fun enviar(peticion: Request): Response = suspendCancellableCoroutine { cont ->
        val llamada = http.newCall(peticion)
        cont.invokeOnCancellation { llamada.cancel() }
        llamada.enqueue(object : Callback {
            override fun onFailure(call: Call, e: IOException) {
                cont.resumeWithException(ErrorApi.ErrorRed(e))
            }

            override fun onResponse(call: Call, response: Response) {
                cont.resume(response)
            }
        })
    }
}
