package com.restaurante.impresion

/** Título y texto de la notificación fija del servicio (RF-02). */
data class TextoNotificacion(val titulo: String, val texto: String) {
    companion object {
        fun de(
            conexion: EstadoConexion,
            impresora: String?,
            disponibilidad: DisponibilidadImpresora,
            retenidos: Int,
        ): TextoNotificacion {
            val estado = when (conexion) {
                EstadoConexion.Conectado -> "Conectado"
                EstadoConexion.Reconectando -> "Reconectando…"
                EstadoConexion.SinConexion -> "Sin conexión"
            }
            val texto = if (impresora == null) {
                "Sin impresora Activa"
            } else {
                val cola = if (retenidos > 0) " · ${ticketsRetenidos(retenidos)}" else ""
                "$impresora: ${disponibilidad.texto}$cola"
            }
            return TextoNotificacion("Impresión · $estado", texto)
        }
    }
}
