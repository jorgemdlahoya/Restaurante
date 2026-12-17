package com.restaurante.impresion

/** Puerto del hub de tiempo real (Art. 3): las pruebas usan un doble; en producción, SignalR. */
interface ConexionHub {
    /** Conecta; lanza `ErrorApi.NoAutorizado` si el servidor responde 401, cualquier otra excepción si falla. */
    suspend fun conectar()
    suspend fun cerrar()
    fun alRecibirNuevoPedido(accion: () -> Unit)
    /** `accion` se invoca cuando la conexión establecida se cae; `causa` puede ser `null`. */
    fun alCerrarse(accion: (Throwable?) -> Unit)
}
