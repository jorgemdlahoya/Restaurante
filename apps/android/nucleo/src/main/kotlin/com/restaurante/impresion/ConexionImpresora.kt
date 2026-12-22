package com.restaurante.impresion

import java.io.Closeable

/** Conexión abierta con la impresora; se cierra con [close]. */
interface ConexionImpresora : Closeable {
    /** Pregunta por el papel; si la impresora no responde, [EstadoPapel.Desconocido]. */
    suspend fun consultarPapel(): EstadoPapel

    /** Envía los bytes tal cual (RNF-02). */
    suspend fun enviar(bytes: ByteArray)
}
