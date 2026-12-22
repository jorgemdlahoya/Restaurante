package com.restaurante.impresion

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.launch

/** Fila de la lista «Con fallo»: un trabajo `Fallido` del servidor y su motivo si se conoce en esta sesión. */
data class FilaFallo(val trabajo: TrabajoImpresion, val motivo: String?)

data class EstadoPantalla(
    val conexion: EstadoConexion,
    val impresoraActiva: String?,
    val aviso: String?,
    val resultados: List<ResultadoTrabajo>,
    val fallos: List<FilaFallo>,
    val retenidos: Int = 0,
    val disponibilidad: DisponibilidadImpresora = DisponibilidadImpresora.SinComprobar,
    val alarma: EstadoAlarma = EstadoAlarma.EN_CALMA,
)

/**
 * Estado que muestra la pantalla principal (RF-19..RF-21): conexión, impresora Activa, aviso, los últimos 20
 * resultados (el más nuevo primero) y la lista «Con fallo». Al abrir carga los `Fallido` del servidor.
 */
class EstadoApp(
    private val procesador: ProcesadorCola,
    cliente: ClienteTiempoReal,
    private val impresoras: ServicioImpresoras,
    private val scope: CoroutineScope,
    private val registro: Registro? = null,
    alarma: StateFlow<EstadoAlarma> = MutableStateFlow(EstadoAlarma.EN_CALMA),
    private val alSilenciar: () -> Unit = {},
) {
    private val resultados = MutableStateFlow<List<ResultadoTrabajo>>(emptyList())
    private val activa = MutableStateFlow(impresoras.activa()?.nombre)

    val estado: StateFlow<EstadoPantalla>

    init {
        // Suscripción inmediata para no perder los resultados que ya estén en el replay del procesador.
        scope.launch(start = CoroutineStart.UNDISPATCHED) {
            procesador.resultados.collect { r ->
                resultados.value = (listOf(r) + resultados.value).take(MAXIMO_RESULTADOS)
            }
        }
        val cola = combine(cliente.estado, activa, procesador.aviso, resultados, procesador.fallos) { c, a, av, r, f ->
            EstadoPantalla(c, a, av, r, f)
        }
        estado = combine(cola, procesador.retenidos, procesador.disponibilidad, alarma) { e, n, impresora, al ->
            e.copy(retenidos = n, disponibilidad = impresora, alarma = al)
        }.stateIn(
            scope,
            SharingStarted.Eagerly,
            EstadoPantalla(
                cliente.estado.value,
                activa.value,
                procesador.aviso.value,
                resultados.value,
                procesador.fallos.value,
                procesador.retenidos.value,
                procesador.disponibilidad.value,
                alarma.value,
            ),
        )
        // Al abrir: la lista «Con fallo» sale del servidor.
        accion { procesador.refrescarFallos() }
    }

    /** Vuelve a leer la impresora Activa (tras elegir otra). */
    fun refrescarImpresora() {
        activa.value = impresoras.activa()?.nombre
    }

    fun reintentar(id: String) = accion { procesador.reintentar(id) }

    fun reintentarTodos() = accion { procesador.reintentarTodos() }

    /** Calla la alarma un rato sin quitar la alerta (RF-15); lo resuelve el motor. */
    fun silenciar() = alSilenciar()

    private fun accion(bloque: suspend () -> Unit) {
        scope.launch {
            try {
                bloque()
            } catch (e: CancellationException) {
                throw e
            } catch (e: ErrorApi.NoAutorizado) {
                // La sesión ya se invalidó sola; la interfaz pedirá volver a vincular.
            } catch (e: Exception) {
                // Un fallo inesperado (p. ej. de red al reclamar) no debe matar el proceso; sólo se anota la clase.
                registro?.error("Acción manual fallida: ${e::class.simpleName}", null)
            }
        }
    }

    private companion object {
        const val MAXIMO_RESULTADOS = 20
    }
}
