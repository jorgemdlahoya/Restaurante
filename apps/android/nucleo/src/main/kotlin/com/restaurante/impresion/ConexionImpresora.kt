package com.restaurante.impresion

import java.io.Closeable

/** Conexión abierta con la impresora; se cierra con [close]. */
interface ConexionImpresora : Closeable {
    /**
     * Pregunta por el papel. Si la impresora no responde en 1 000 ms, o la respuesta no se entiende,
     * [EstadoPapel.Desconocido]. Si la conexión falla al escribir la consulta o al leer la respuesta, lanza
     * [ErrorImpresora] ([ErrorImpresora.ErrorEnvio], o [ErrorImpresora.PermisoDenegado] si falta el permiso): el
     * trabajo queda retenido (RF-08, RF-09).
     */
    suspend fun consultarPapel(): EstadoPapel

    /** Envía los bytes tal cual (RNF-02). */
    suspend fun enviar(bytes: ByteArray)
}
