package com.restaurante.impresion

import java.io.Closeable

/** Conexión abierta con la impresora; se cierra con [close]. */
interface ConexionImpresora : Closeable {
    /**
     * Pregunta por el papel. Si la impresora no responde en 1 000 ms, o la respuesta no se entiende,
     * [EstadoPapel.Desconocido]. Sólo lanza [ErrorImpresora] si no se puede escribir la consulta
     * ([ErrorImpresora.ErrorEnvio], o [ErrorImpresora.PermisoDenegado] si falta el permiso).
     */
    suspend fun consultarPapel(): EstadoPapel

    /** Envía los bytes tal cual (RNF-02). */
    suspend fun enviar(bytes: ByteArray)
}
