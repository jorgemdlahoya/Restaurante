package com.restaurante.impresion

import com.google.gson.Gson
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class ConexionHubSignalRTest {
    @Test
    @DisplayName("028/RF-09: la carga objeto {pedidoId} del hub se lee con el tipo del handler")
    fun cargaObjetoDelHub() {
        val aviso = Gson().fromJson("""{"pedidoId":"abc-123"}""", AvisoPedido::class.java)

        assertEquals("abc-123", aviso.pedidoId)
    }

    @Test
    @DisplayName("028/RF-17: sólo un 401 de negociación cuenta como no autorizado")
    fun detecta401Estricto() {
        assertTrue(indicaNoAutorizado("Unexpected status code returned from negotiate: 401."))
        assertFalse(indicaNoAutorizado("Failed to connect: host:5401 unreachable"))
        assertFalse(indicaNoAutorizado("error 4401 en la red"))
        assertFalse(indicaNoAutorizado("connect to srv:401 timed out"))
        assertFalse(indicaNoAutorizado("Unexpected status code returned from negotiate: 500."))
        assertFalse(indicaNoAutorizado(null))
    }
}
