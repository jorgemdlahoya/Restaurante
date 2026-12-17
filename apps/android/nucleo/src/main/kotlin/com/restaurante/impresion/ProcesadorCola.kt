package com.restaurante.impresion

/** Procesa la cola del servidor: reclama, imprime el ticket tal cual e informa el resultado. */
class ProcesadorCola(
    private val api: ClienteImpresionApi,
    private val impresora: ImpresoraPuerto,
    private val registro: Registro,
) {
    /**
     * Una pasada: lista y procesa de uno en uno, en el orden del servidor, los trabajos `Pendiente` o `Enviado`.
     * Un 409/404 al reclamar salta el trabajo. Un 401 corta el ciclo (propaga `NoAutorizado`).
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
            }
            impresora.imprimir(reclamado.ticket)
            api.informarResultado(trabajo.id, true)
            registro.info("Trabajo ${trabajo.id} impreso")
        }
    }
}
