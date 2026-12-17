package com.restaurante.impresion

import com.microsoft.signalr.HubConnection
import com.microsoft.signalr.HubConnectionBuilder
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/**
 * Hub real con `com.microsoft.signalr`. Sin prueba automática: la conexión real se verifica a mano.
 * Nunca registra ni incluye en mensajes el código ni la URL (Art. 1).
 */
class ConexionHubSignalR(private val vinculacion: () -> Vinculacion?) : ConexionHub {
    private var conexion: HubConnection? = null
    private var nuevoPedido: () -> Unit = {}
    private var cerrado: (Throwable?) -> Unit = {}

    override fun alRecibirNuevoPedido(accion: () -> Unit) { nuevoPedido = accion }

    override fun alCerrarse(accion: (Throwable?) -> Unit) { cerrado = accion }

    override suspend fun conectar() {
        val v = vinculacion() ?: throw ErrorApi.NoAutorizado()
        val url = "${v.servidor.trimEnd('/')}/api/r/${v.restaurante}/s/${v.sucursal}/impresion/tiempo-real"
        val hub = HubConnectionBuilder.create(url)
            .withHeader("X-Codigo-Dispositivo", v.codigo)
            .build()
        hub.on("NuevoPedidoGuardado", { _: String? -> nuevoPedido() }, String::class.java)
        hub.onClosed { causa -> cerrado(causa) }
        try {
            withContext(Dispatchers.IO) { hub.start().blockingAwait() }
        } catch (e: Exception) {
            runCatching { hub.stop() }
            // El mensaje original podría incluir la URL: se descarta y no se propaga como causa.
            if (e.message?.contains("401") == true) throw ErrorApi.NoAutorizado()
            throw ErrorApi.ErrorRed(null)
        }
        conexion = hub
    }

    override suspend fun cerrar() {
        val hub = conexion ?: return
        conexion = null
        withContext(Dispatchers.IO) { runCatching { hub.stop().blockingAwait() } }
    }
}
