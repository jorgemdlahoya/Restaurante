package com.restaurante.impresion

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.launch

/**
 * Arranque: con vinculación levanta el hub y pide ciclos (al abrir, en cada conexión y en cada aviso); sin ella no
 * conecta ni pide ciclos; al desvincular detiene el hub y, si se vincula de nuevo (o cambia la vinculación), arranca.
 */
class Orquestador(
    private val sesion: SesionVinculacion,
    private val cliente: ClienteTiempoReal,
    private val procesador: SolicitudCiclo,
) {
    fun iniciar(scope: CoroutineScope) {
        // Los colectores se suscriben antes de arrancar el hub para no perder avisos ni la primera conexión.
        scope.launch(start = CoroutineStart.UNDISPATCHED) {
            cliente.avisos.collect { procesador.solicitarCiclo() }
        }
        scope.launch(start = CoroutineStart.UNDISPATCHED) {
            cliente.conexiones.collect { procesador.solicitarCiclo() }
        }
        scope.launch(start = CoroutineStart.UNDISPATCHED) {
            var vinculado = false
            sesion.actual.collect { v ->
                if (vinculado) cliente.detener()
                vinculado = v != null
                if (v != null) {
                    cliente.iniciar(scope)
                    procesador.solicitarCiclo()
                }
            }
        }
    }
}
