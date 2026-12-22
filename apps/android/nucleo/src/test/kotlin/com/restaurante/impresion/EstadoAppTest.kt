package com.restaurante.impresion

import com.restaurante.impresion.dobles.AlmacenPreferenciasEnMemoria
import com.restaurante.impresion.dobles.AlmacenVinculacionEnMemoria
import com.restaurante.impresion.dobles.ConexionHubFalsa
import com.restaurante.impresion.dobles.EsperaInmediata
import com.restaurante.impresion.dobles.ImpresoraFalsa
import com.restaurante.impresion.dobles.ServidorImpresionFalso
import com.restaurante.impresion.dobles.TrabajoFalso
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.isActive
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import okhttp3.OkHttpClient
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.Base64

class EstadoAppTest {
    private var falso: ServidorImpresionFalso? = null
    private val scope = CoroutineScope(Job() + Dispatchers.Unconfined)

    @AfterEach
    fun cerrar() {
        falso?.cerrar()
        scope.coroutineContext[Job]?.cancel()
    }

    private val ticket = byteArrayOf(0x1B, 0x40, 0x41, 0x0A, 0x1D, 0x56, 0x42, 0x03)
    private fun b64() = Base64.getEncoder().encodeToString(ticket)

    private class Montaje(
        val servidor: ServidorImpresionFalso,
        val impresora: ImpresoraFalsa,
        val proc: ProcesadorCola,
        val app: EstadoApp,
    )

    private fun montar(
        trabajos: List<TrabajoFalso>,
        falla: ErrorImpresora? = null,
        alarma: StateFlow<EstadoAlarma>? = null,
        alSilenciar: () -> Unit = {},
    ): Montaje {
        val bitacora = mutableListOf<String>()
        val servidor = ServidorImpresionFalso(trabajos, bitacora)
        servidor.iniciar()
        falso = servidor
        val v = Vinculacion(servidor.baseUrl(), "la-esquina", "centro", "SECRETO-43")
        val sesion = SesionVinculacion(AlmacenVinculacionEnMemoria(v))
        val api = ClienteImpresionApi(sesion, OkHttpClient())
        val impresora = ImpresoraFalsa(bitacora, falla)
        val registro = object : Registro {
            override fun info(mensaje: String) {}
            override fun error(mensaje: String, causa: Throwable?) {}
        }
        val activa = ImpresoraEmparejada("Térmica", "AA:BB")
        val preferencias = AlmacenPreferenciasEnMemoria(activa)
        val proc = ProcesadorCola(api, impresora, registro, EsperaInmediata(), preferencias, scope)
        val cliente = ClienteTiempoReal(ConexionHubFalsa(), EsperaInmediata(), registro, sesion)
        val servicio = ServicioImpresoras(impresora, preferencias)
        // Sin alarma se construye como en la 028, con los valores por defecto.
        val app = if (alarma == null) {
            EstadoApp(proc, cliente, servicio, scope)
        } else {
            EstadoApp(proc, cliente, servicio, scope, alarma = alarma, alSilenciar = alSilenciar)
        }
        return Montaje(servidor, impresora, proc, app)
    }

    private suspend fun esperarEstado(m: Montaje, condicion: (EstadoPantalla) -> Boolean): EstadoPantalla =
        withContext(Dispatchers.Default) { withTimeout(5000) { m.app.estado.first(condicion) } }

    @Test
    @DisplayName("028/RF-19: el estado expone conexión, impresora Activa y los últimos 20 resultados")
    fun expone20Resultados() = runTest {
        val trabajos = (1..25).map { TrabajoFalso("t$it", "Cocina", ticketBase64 = b64()) }
        val m = montar(trabajos)

        m.proc.ciclo()

        val e = m.app.estado.value
        assertEquals(EstadoConexion.SinConexion, e.conexion)
        assertEquals("Térmica", e.impresoraActiva)
        assertEquals(20, e.resultados.size)
        assertEquals("t25", e.resultados.first().trabajo.id)
        assertEquals("t6", e.resultados.last().trabajo.id)
        assertTrue(e.fallos.isEmpty())
    }

    @Test
    @DisplayName("028/RF-20: «Con fallo» sale de los Fallido del servidor, con motivo si se conoce")
    fun listaConFallo() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("a", "Cocina", "Pendiente", b64()),
                TrabajoFalso("b", "Barra", "Fallido", b64()),
            ),
            falla = ErrorImpresora.NoConectada(),
        )

        // Al abrir: la lista se carga del servidor, sin motivo conocido.
        val alAbrir = esperarEstado(m) { it.fallos.isNotEmpty() }
        assertEquals(listOf("b" to null), alAbrir.fallos.map { it.trabajo.id to it.motivo })

        // En el ciclo: «a» falla con motivo de la sesión.
        m.proc.ciclo()
        val tras = m.app.estado.value.fallos.associate { it.trabajo.id to it.motivo }
        assertEquals(mapOf("a" to "Impresora no conectada", "b" to null), tras)

        // Un ciclo nuevo rehace la lista desde el servidor y conserva el motivo de la sesión.
        m.proc.ciclo()
        assertEquals(
            listOf("a" to "Impresora no conectada", "b" to null),
            m.app.estado.value.fallos.map { it.trabajo.id to it.motivo },
        )
        assertNull(m.app.estado.value.fallos.first { it.trabajo.id == "b" }.motivo)
    }

    @Test
    @DisplayName("028/RF-21: reintentar reclama, imprime e informa ese trabajo")
    fun reintentaUno() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Cocina", "Fallido", b64()),
                TrabajoFalso("t2", "Cocina", "Fallido", b64()),
            ),
        )
        esperarEstado(m) { it.fallos.size == 2 }

        m.app.reintentar("t1")
        val e = esperarEstado(m) { it.fallos.size == 1 && it.resultados.isNotEmpty() }

        assertEquals(listOf("t1"), m.servidor.reclamos)
        assertEquals(1, m.impresora.impresiones.size)
        assertEquals(listOf("t1" to "{\"impreso\":true}"), m.servidor.resultados)
        assertEquals("t2", e.fallos.single().trabajo.id)
        assertEquals("t1", e.resultados.first().trabajo.id)
        assertTrue(e.resultados.first().impreso)
    }

    @Test
    @DisplayName("028/RF-21: reintentar todos procesa los Fallido en orden y deja en la lista los que vuelven a fallar con su nuevo motivo")
    fun reintentaTodos() = runTest {
        val m = montar(
            listOf(
                TrabajoFalso("t1", "Cocina", "Fallido", b64()),
                TrabajoFalso("t2", "Cocina", "Fallido", ""), // ticket inválido: vuelve a fallar
                TrabajoFalso("t3", "Cocina", "Fallido", b64()),
                TrabajoFalso("t4", "Cocina", "Pendiente", b64()), // no es Fallido: no se toca
                TrabajoFalso("t5", "Cocina", "Fallido", b64(), reclamo = 409, mensajeReclamo = "otro"),
            ),
        )

        m.proc.reintentarTodos()

        assertEquals(listOf("t1", "t2", "t3", "t5"), m.servidor.reclamos)
        assertEquals(2, m.impresora.impresiones.size)
        val e = m.app.estado.value
        assertEquals(listOf("t1", "t2", "t3"), e.resultados.map { it.trabajo.id }.reversed())
        assertEquals(
            listOf("t2" to "Ticket inválido", "t5" to null),
            e.fallos.map { it.trabajo.id to it.motivo },
        )
    }

    @Test
    @DisplayName("028/RF-21: un error de red al reintentar no se propaga ni mata el proceso")
    fun reintentarConErrorDeRedNoPropaga() = runTest {
        val m = montar(listOf(TrabajoFalso("t1", "Cocina", "Fallido", b64(), reclamo = 500)))
        esperarEstado(m) { it.fallos.size == 1 }

        m.app.reintentar("t1")
        m.app.reintentarTodos()

        withContext(Dispatchers.Default) { withTimeout(5000) { while (m.servidor.reclamos.size < 2) delay(10) } }
        assertEquals(listOf("t1", "t1"), m.servidor.reclamos)
        assertTrue(scope.isActive)
        assertEquals(1, m.app.estado.value.fallos.size)
    }

    @Test
    @DisplayName("029/RF-07: la pantalla principal ya no pide mantener la pantalla encendida")
    fun noMantieneEncendida() {
        assertFalse(PoliticaPantalla.MANTENER_ENCENDIDA_EN_PRINCIPAL)
    }

    @Test
    @DisplayName("029/RF-02: la pantalla expone retenidos, disponibilidad y alarma, y silenciar llega al motor")
    fun exponeRetenidosDisponibilidadYAlarma() = runTest {
        val alarma = MutableStateFlow(EstadoAlarma.EN_CALMA)
        var silencios = 0
        val m = montar(
            listOf(TrabajoFalso("t1", "Cocina", "Pendiente", b64())),
            alarma = alarma,
            alSilenciar = { silencios++ },
        )
        m.impresora.fallaAlAbrir = ErrorImpresora.NoConectada()

        m.proc.ciclo()
        val sonando = EstadoAlarma(activa = true, sonando = true, motivos = listOf("1 ticket con fallo"))
        alarma.value = sonando
        m.app.silenciar()

        val e = m.app.estado.value
        assertEquals(1, e.retenidos)
        assertEquals(DisponibilidadImpresora.NoDisponible("Impresora no conectada"), e.disponibilidad)
        assertEquals(sonando, e.alarma)
        assertEquals(1, silencios)
    }
}
