package com.restaurante.impresion

import com.microsoft.signalr.HubConnection
import com.microsoft.signalr.HubConnectionBuilder
import io.reactivex.rxjava3.core.Completable
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException

/** Carga del evento `NuevoPedidoGuardado`: el servidor envía un objeto `{ "pedidoId": ... }`, no un texto. */
class AvisoPedido(val pedidoId: String? = null)

private val patron401 = Regex("""(?<![\w:.])401(?!\w)""")

/** `true` sólo si el mensaje de negociación indica un estado 401 (no «4401», «5401» ni un puerto «:401»). */
internal fun indicaNoAutorizado(mensaje: String?): Boolean = mensaje != null && patron401.containsMatchIn(mensaje)

/** Espera un `Completable` de forma cancelable: al cancelar, se descarta la suscripción. */
private suspend fun Completable.esperar() = suspendCancellableCoroutine<Unit> { cont ->
    val d = subscribe({ cont.resume(Unit) }, { cont.resumeWithException(it) })
    cont.invokeOnCancellation { d.dispose() }
}

/**
 * Hub real con `com.microsoft.signalr`. Sin prueba automática de red: la conexión real se verifica a mano.
 * Nunca registra ni incluye en mensajes el código ni la URL (Art. 1).
 */
class ConexionHubSignalR(private val vinculacion: () -> Vinculacion?) : ConexionHub {
    @Volatile private var conexion: HubConnection? = null
    @Volatile private var nuevoPedido: () -> Unit = {}
    @Volatile private var cerrado: (Throwable?) -> Unit = {}

    override fun alRecibirNuevoPedido(accion: () -> Unit) { nuevoPedido = accion }

    override fun alCerrarse(accion: (Throwable?) -> Unit) { cerrado = accion }

    override suspend fun conectar() {
        val v = vinculacion() ?: throw ErrorApi.NoAutorizado()
        val url = "${v.servidor.trimEnd('/')}/api/r/${v.restaurante}/s/${v.sucursal}/impresion/tiempo-real"
        val hub = HubConnectionBuilder.create(url)
            .withHeader("X-Codigo-Dispositivo", v.codigo)
            .build()
        hub.on("NuevoPedidoGuardado", { _: AvisoPedido? -> nuevoPedido() }, AvisoPedido::class.java)
        hub.onClosed { causa -> cerrado(causa) }
        try {
            hub.start().esperar()
        } catch (e: CancellationException) {
            runCatching { hub.stop() }
            throw e
        } catch (e: Exception) {
            runCatching { hub.stop() }
            // El mensaje original podría incluir la URL: se descarta y no se propaga como causa.
            if (indicaNoAutorizado(e.message)) throw ErrorApi.NoAutorizado()
            throw ErrorApi.ErrorRed(null)
        }
        conexion = hub
    }

    override suspend fun cerrar() {
        val hub = conexion ?: return
        conexion = null
        try {
            hub.stop().esperar()
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            // Cierre best-effort: el hub ya no se usa.
        }
    }
}
