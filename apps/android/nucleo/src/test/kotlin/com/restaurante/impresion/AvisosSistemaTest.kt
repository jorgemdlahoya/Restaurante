package com.restaurante.impresion

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class AvisosSistemaTest {
    @Test
    @DisplayName("029/RF-05: sin exclusión de batería se muestra el aviso de batería")
    fun avisoDeBateria() {
        assertEquals(
            "Android puede pausar la impresión: excluye la app de la optimización de batería",
            AvisosSistema.BATERIA,
        )
        assertTrue(AvisosSistema.BATERIA in AvisosSistema.avisos(false, false, false))
        assertTrue(AvisosSistema.avisos(true, false, false).isEmpty())
    }

    @Test
    @DisplayName("029/RF-06: en Android 13+ sin permiso de notificaciones se muestra su aviso")
    fun avisoDeNotificaciones() {
        assertEquals(
            "Sin permiso de notificaciones no verás el estado ni la alarma fuera de la app",
            AvisosSistema.NOTIFICACIONES,
        )
        assertEquals(listOf(AvisosSistema.NOTIFICACIONES), AvisosSistema.avisos(true, true, false))
        assertTrue(AvisosSistema.avisos(true, true, true).isEmpty())
        assertTrue(AvisosSistema.avisos(true, false, false).isEmpty())
    }
}
