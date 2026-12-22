package com.restaurante.impresion

sealed interface ResultadoLista {
    data class Lista(val impresoras: List<ImpresoraEmparejada>, val activa: ImpresoraEmparejada?) : ResultadoLista
    data class NoDisponible(val mensaje: String) : ResultadoLista
}

sealed interface ResultadoPrueba {
    data object Impreso : ResultadoPrueba
    data class Fallo(val mensaje: String) : ResultadoPrueba
}

/**
 * Lista las impresoras emparejadas, guarda la Activa y manda el ticket de prueba (RF-05..RF-08).
 * La impresión siempre va a la Activa que el adaptador lee de las preferencias.
 */
class ServicioImpresoras(
    private val impresora: ImpresoraPuerto,
    private val preferencias: AlmacenPreferencias,
    private val enTurno: suspend (suspend () -> ResultadoPrueba) -> ResultadoPrueba = { it() },
) {
    fun emparejadas(): ResultadoLista = try {
        ResultadoLista.Lista(impresora.listarEmparejadas(), preferencias.leerActiva())
    } catch (e: ErrorImpresora) {
        ResultadoLista.NoDisponible(mensajePara(e))
    }

    /** La impresora Activa guardada, si hay. */
    fun activa(): ImpresoraEmparejada? = preferencias.leerActiva()

    fun elegir(i: ImpresoraEmparejada) {
        preferencias.guardarActiva(i)
    }

    suspend fun imprimirPrueba(): ResultadoPrueba {
        if (preferencias.leerActiva() == null) return ResultadoPrueba.Fallo(MENSAJE_ELEGIR)
        return enTurno {
            try {
                impresora.imprimir(TicketPrueba.bytes())
                ResultadoPrueba.Impreso
            } catch (e: ErrorImpresora) {
                ResultadoPrueba.Fallo(mensajePara(e))
            }
        }
    }

    private fun mensajePara(e: ErrorImpresora): String = when (e) {
        is ErrorImpresora.PermisoDenegado -> "Concede el permiso de Bluetooth"
        is ErrorImpresora.NoConectada,
        is ErrorImpresora.NoEmparejada,
        is ErrorImpresora.BluetoothApagado,
        is ErrorImpresora.ErrorEnvio,
        -> MENSAJE_ENCENDER
    }

    private companion object {
        const val MENSAJE_ELEGIR = "Elige una impresora"
        const val MENSAJE_ENCENDER = "Enciende la impresora y el Bluetooth"
    }
}
