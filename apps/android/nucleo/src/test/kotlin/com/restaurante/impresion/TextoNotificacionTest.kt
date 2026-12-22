package com.restaurante.impresion

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class TextoNotificacionTest {
    @Test
    @DisplayName("029/RF-02: el texto de la notificación muestra conexión, impresora, disponibilidad y retenidos")
    fun textoDeLaNotificacion() {
        val noDisponible = DisponibilidadImpresora.NoDisponible("Impresora no conectada")

        assertEquals(
            TextoNotificacion("Impresión · Conectado", "Termica 58: Lista"),
            TextoNotificacion.de(EstadoConexion.Conectado, "Termica 58", DisponibilidadImpresora.Lista, 0),
        )
        assertEquals(
            TextoNotificacion("Impresión · Reconectando…", "Termica 58: No disponible · 3 tickets retenidos"),
            TextoNotificacion.de(EstadoConexion.Reconectando, "Termica 58", noDisponible, 3),
        )
        assertEquals(
            TextoNotificacion("Impresión · Sin conexión", "Sin impresora Activa"),
            TextoNotificacion.de(EstadoConexion.SinConexion, null, DisponibilidadImpresora.SinComprobar, 0),
        )
        assertEquals(
            "Termica 58: Sin papel · 1 ticket retenido",
            TextoNotificacion.de(EstadoConexion.Conectado, "Termica 58", DisponibilidadImpresora.SinPapel, 1).texto,
        )
    }
}
