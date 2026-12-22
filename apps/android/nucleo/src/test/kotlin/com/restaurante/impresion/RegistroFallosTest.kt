package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenEventosEnMemoria
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.Clock
import java.time.Instant
import java.time.ZoneId
import java.time.ZoneOffset

@OptIn(ExperimentalCoroutinesApi::class)
class RegistroFallosTest {

    private class RelojAjustable(var ahora: Instant = Instant.parse("2026-12-22T10:00:00Z")) : Clock() {
        override fun instant(): Instant = ahora
        override fun getZone(): ZoneId = ZoneOffset.UTC
        override fun withZone(zone: ZoneId): Clock = this
    }

    private class RegistroEnLista : Registro {
        val lineas = mutableListOf<String>()
        override fun info(mensaje: String) {
            lineas += mensaje
        }

        override fun error(mensaje: String, causa: Throwable?) {
            lineas += mensaje
        }
    }

    private val almacen = AlmacenEventosEnMemoria()
    private val reloj = RelojAjustable()
    private val log = RegistroEnLista()

    private fun registroFallos() = RegistroFallos(almacen, reloj, log)

    @Test
    @DisplayName("029/RF-17: anota sólo los cambios de impresora y de conexión y cada fallo de envío")
    fun `anota solo los cambios y cada fallo de envio`() = runTest {
        val disponibilidad = MutableStateFlow<DisponibilidadImpresora>(DisponibilidadImpresora.SinComprobar)
        val conexion = MutableStateFlow(EstadoConexion.Conectado)
        val fallosEnvio = MutableSharedFlow<String>(extraBufferCapacity = 8)
        val registro = registroFallos()
        ObservadorFallos(disponibilidad, conexion, fallosEnvio, registro).iniciar(backgroundScope)
        runCurrent()

        fun anotados() = registro.eventos.value.reversed().map { it.tipo to it.motivo }
        fun impresora(valor: DisponibilidadImpresora) {
            disponibilidad.value = valor
            runCurrent()
        }
        fun hub(valor: EstadoConexion) {
            conexion.value = valor
            runCurrent()
        }

        val apagada = DisponibilidadImpresora.NoDisponible("Bluetooth apagado")
        repeat(3) { impresora(apagada) }
        impresora(DisponibilidadImpresora.Lista)
        assertEquals(
            listOf(
                TipoEvento.ImpresoraNoDisponible to "Bluetooth apagado",
                TipoEvento.ImpresoraLista to "Impresora lista",
            ),
            anotados(),
        )

        hub(EstadoConexion.Reconectando)
        hub(EstadoConexion.SinConexion)
        hub(EstadoConexion.Reconectando)
        hub(EstadoConexion.Conectado)
        assertEquals(
            listOf(
                TipoEvento.ConexionPerdida to "Conexión con el servidor perdida",
                TipoEvento.ConexionRestablecida to "Conexión con el servidor restablecida",
            ),
            anotados().drop(2),
        )

        repeat(2) { fallosEnvio.tryEmit("Error al enviar a la impresora") }
        runCurrent()
        assertEquals(List(2) { TipoEvento.ErrorEnvio to "Error al enviar a la impresora" }, anotados().drop(4))

        impresora(DisponibilidadImpresora.SinPapel)
        impresora(DisponibilidadImpresora.NoDisponible("Impresora no conectada"))
        impresora(apagada)
        impresora(DisponibilidadImpresora.SinComprobar)
        impresora(DisponibilidadImpresora.Lista)
        assertEquals(
            listOf(
                TipoEvento.SinPapel to "Impresora sin papel",
                TipoEvento.ImpresoraNoDisponible to "Impresora no conectada",
                TipoEvento.ImpresoraNoDisponible to "Bluetooth apagado",
            ),
            anotados().drop(6),
        )
    }

    @Test
    @DisplayName("029/RF-17: el primer «Conectado» y la primera impresora lista no se anotan")
    fun `el arranque normal no anota nada`() = runTest {
        val disponibilidad = MutableStateFlow<DisponibilidadImpresora>(DisponibilidadImpresora.SinComprobar)
        val conexion = MutableStateFlow(EstadoConexion.Reconectando)
        val registro = registroFallos()
        ObservadorFallos(disponibilidad, conexion, MutableSharedFlow(), registro).iniciar(backgroundScope)
        runCurrent()

        conexion.value = EstadoConexion.Conectado
        disponibilidad.value = DisponibilidadImpresora.Lista
        runCurrent()

        assertEquals(emptyList<EventoFallo>(), registro.eventos.value)
    }

    @Test
    @DisplayName("029/RF-18: conserva los últimos 200 eventos y los relee del almacén sin código ni datos del ticket")
    fun `conserva 200 eventos y los relee del almacen`() {
        val codigo = "CODIGO-VINCULACION-4821"
        val registro = registroFallos()
        val motivos = listOf(ErrorImpresora.NoConectada().motivo, ErrorImpresora.ErrorEnvio().motivo)

        (1..205).forEach { n ->
            reloj.ahora = Instant.ofEpochSecond(n.toLong())
            registro.anotar(TipoEvento.ErrorEnvio, motivos[n % 2])
        }

        assertEquals(200, almacen.guardados.size)
        assertEquals(Instant.ofEpochSecond(6).toString(), registro.eventos.value.last().instante)
        assertEquals(registro.eventos.value, registroFallos().eventos.value)
        assertFalse(almacen.guardados.any { codigo in it.toString() })
    }

    @Test
    @DisplayName("029/RF-18: si el almacén falla al leer o al guardar, empieza vacío y sigue anotando")
    fun `un almacen que falla no detiene el registro`() {
        almacen.fallaAlLeer = true
        almacen.fallaAlGuardar = true

        val registro = registroFallos()
        assertEquals(emptyList<EventoFallo>(), registro.eventos.value)
        registro.anotar(TipoEvento.SinPapel, "Impresora sin papel")

        assertEquals(listOf("Impresora sin papel"), registro.eventos.value.map { it.motivo })
        assertTrue(log.lineas.any { "IllegalStateException" in it })
        assertFalse(log.lineas.any { "archivo dañado" in it || "disco lleno" in it })
    }

    @Test
    @DisplayName("029/RF-19: el registro distingue el tipo de evento en el texto")
    fun `el texto distingue el tipo de evento`() {
        val motivo = "Error al enviar a la impresora"
        fun texto(tipo: TipoEvento, m: String = motivo) =
            EventoFallo("2026-12-22T10:00:00Z", tipo, m).textoParaPantalla()

        assertEquals("No disponible: $motivo", texto(TipoEvento.ImpresoraNoDisponible))
        assertEquals("Ticket con fallo: $motivo", texto(TipoEvento.ErrorEnvio))
        for (tipo in listOf(
            TipoEvento.SinPapel,
            TipoEvento.ImpresoraLista,
            TipoEvento.ConexionPerdida,
            TipoEvento.ConexionRestablecida,
        )) {
            assertEquals("Impresora lista", texto(tipo, "Impresora lista"))
        }
    }

    @Test
    @DisplayName("029/RF-19: lista los eventos del más reciente al más antiguo")
    fun `lista del mas reciente al mas antiguo`() {
        val registro = registroFallos()

        registro.anotar(TipoEvento.ConexionPerdida, "Conexión con el servidor perdida")
        reloj.ahora = reloj.ahora.plusSeconds(90)
        registro.anotar(TipoEvento.ConexionRestablecida, "Conexión con el servidor restablecida")

        assertEquals(
            listOf("2026-12-22T10:01:30Z", "2026-12-22T10:00:00Z"),
            registro.eventos.value.map { it.instante },
        )
        assertEquals(registro.eventos.value, almacen.guardados)
    }
}
