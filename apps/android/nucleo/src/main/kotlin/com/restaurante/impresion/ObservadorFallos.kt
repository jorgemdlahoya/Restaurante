package com.restaurante.impresion

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

/** Anota en [registro] los cambios de impresora y de conexión y cada fallo de envío (RF-17). */
class ObservadorFallos(
    private val disponibilidad: StateFlow<DisponibilidadImpresora>,
    private val conexion: StateFlow<EstadoConexion>,
    private val fallosEnvio: SharedFlow<String>,
    private val registro: RegistroFallos,
) {
    // Sin despacho previo: al volver ya está suscrito y no se pierde un fallo de envío emitido enseguida.
    fun iniciar(scope: CoroutineScope): Job = scope.launch(start = CoroutineStart.UNDISPATCHED) {
        launch(start = CoroutineStart.UNDISPATCHED) { observarImpresora() }
        launch(start = CoroutineStart.UNDISPATCHED) { observarConexion() }
        launch(start = CoroutineStart.UNDISPATCHED) {
            fallosEnvio.collect { registro.anotar(TipoEvento.ErrorEnvio, it) }
        }
    }

    private suspend fun observarImpresora() {
        var anterior: DisponibilidadImpresora = DisponibilidadImpresora.SinComprobar
        disponibilidad.collect { actual ->
            when (actual) {
                is DisponibilidadImpresora.NoDisponible ->
                    registro.anotar(TipoEvento.ImpresoraNoDisponible, actual.motivo)
                DisponibilidadImpresora.SinPapel -> registro.anotar(TipoEvento.SinPapel, MOTIVO_SIN_PAPEL)
                // Sólo es noticia si antes estaba mal; la primera comprobación correcta no lo es.
                DisponibilidadImpresora.Lista ->
                    if (anterior is DisponibilidadImpresora.NoDisponible ||
                        anterior == DisponibilidadImpresora.SinPapel
                    ) {
                        registro.anotar(TipoEvento.ImpresoraLista, MOTIVO_IMPRESORA_LISTA)
                    }
                DisponibilidadImpresora.SinComprobar -> Unit
            }
            anterior = actual
        }
    }

    private suspend fun observarConexion() {
        var anterior: EstadoConexion? = null
        var perdida = false
        conexion.collect { actual ->
            if (anterior == EstadoConexion.Conectado && actual != EstadoConexion.Conectado) {
                perdida = true
                registro.anotar(TipoEvento.ConexionPerdida, MOTIVO_CONEXION_PERDIDA)
            } else if (perdida && actual == EstadoConexion.Conectado) {
                perdida = false
                registro.anotar(TipoEvento.ConexionRestablecida, MOTIVO_CONEXION_RESTABLECIDA)
            }
            anterior = actual
        }
    }
}
