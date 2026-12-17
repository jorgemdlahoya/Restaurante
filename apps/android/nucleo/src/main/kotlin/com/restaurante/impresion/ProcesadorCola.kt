package com.restaurante.impresion

import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharedFlow
import java.time.Clock

/** Procesa la cola del servidor: reclama, imprime el ticket tal cual e informa el resultado. */
class ProcesadorCola(
    private val api: ClienteImpresionApi,
    private val impresora: ImpresoraPuerto,
    private val registro: Registro,
    private val espera: Espera,
    private val reloj: Clock = Clock.systemUTC(),
) {
    // replay + DROP_OLDEST: emitir sin colector nunca suspende el ciclo.
    private val emisor = MutableSharedFlow<ResultadoTrabajo>(
        replay = 20,
        onBufferOverflow = BufferOverflow.DROP_OLDEST,
    )

    /** Un resultado por trabajo procesado (impreso o fallido, informado o no). */
    val resultados: SharedFlow<ResultadoTrabajo> = emisor

    /**
     * Una pasada: lista y procesa de uno en uno, en el orden del servidor, los trabajos `Pendiente` o `Enviado`
     * (los `Fallido` nunca se reclaman: RF-18). Un 409/404 al reclamar salta el trabajo; un fallo de la impresora o
     * un ticket inválido se informan como `impreso:false` y el ciclo sigue. Un 401 corta el ciclo (propaga
     * `NoAutorizado`), igual que cualquier otro error de transporte al reclamar.
     * Nunca se registran los bytes del ticket.
     */
    internal suspend fun ciclo() {
        for (trabajo in api.listarTrabajos()) {
            if (trabajo.estado != "Pendiente" && trabajo.estado != "Enviado") continue
            val reclamado = try {
                api.reclamar(trabajo.id)
            } catch (e: ErrorApi.Conflicto) {
                registro.info("Trabajo ${trabajo.id} no reclamado: lo tiene otro dispositivo o fue cancelado")
                continue
            } catch (e: ErrorApi.NoEncontrado) {
                registro.info("Trabajo ${trabajo.id} no reclamado: no encontrado")
                continue
            } catch (e: ErrorApi.TicketInvalido) {
                registro.info("Trabajo ${trabajo.id} con ticket inválido: no se imprime")
                informar(trabajo, impreso = false, motivo = MOTIVO_TICKET_INVALIDO)
                continue
            }
            try {
                impresora.imprimir(reclamado.ticket)
            } catch (e: ErrorImpresora) {
                registro.info("Trabajo ${trabajo.id} no impreso: ${e.motivo}")
                informar(trabajo, impreso = false, motivo = e.motivo)
                continue
            }
            registro.info("Trabajo ${trabajo.id} impreso")
            informar(trabajo, impreso = true, motivo = null)
        }
    }

    /**
     * Informa el resultado con hasta 3 intentos (esperas de 1000 y 2000 ms) ante errores de red/5xx, sin volver a
     * imprimir. 409/404: se da por terminado. 401: propaga. Si no llega, el resultado se emite con aviso.
     */
    private suspend fun informar(trabajo: TrabajoImpresion, impreso: Boolean, motivo: String?) {
        var motivoFinal = motivo
        var intento = 1
        while (true) {
            try {
                api.informarResultado(trabajo.id, impreso)
                break
            } catch (e: ErrorApi.Conflicto) {
                registro.info("Resultado del trabajo ${trabajo.id} no aceptado: no está reclamado por este dispositivo")
                break
            } catch (e: ErrorApi.NoEncontrado) {
                registro.info("Resultado del trabajo ${trabajo.id} no aceptado: no encontrado")
                break
            } catch (e: ErrorApi.ErrorRed) {
                if (intento == INTENTOS_INFORME) {
                    registro.error("No se pudo informar el resultado del trabajo ${trabajo.id}", null)
                    motivoFinal = MOTIVO_INFORME_FALLIDO
                    break
                }
                espera.esperar(ESPERAS_INFORME_MS[intento - 1])
                intento++
            }
        }
        emisor.emit(ResultadoTrabajo(trabajo, impreso, motivoFinal, reloj.instant()))
    }

    private companion object {
        const val INTENTOS_INFORME = 3
        val ESPERAS_INFORME_MS = longArrayOf(1000, 2000)
        const val MOTIVO_TICKET_INVALIDO = "Ticket inválido"
        const val MOTIVO_INFORME_FALLIDO = "No se pudo informar el resultado"
    }
}
