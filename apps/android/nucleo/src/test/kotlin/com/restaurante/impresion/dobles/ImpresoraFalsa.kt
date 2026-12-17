package com.restaurante.impresion.dobles

import com.restaurante.impresion.ErrorImpresora
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ImpresoraPuerto
import kotlinx.coroutines.CompletableDeferred
import java.util.concurrent.atomic.AtomicInteger

/**
 * Impresora de prueba: guarda los bytes recibidos y anota cada impresión en la bitácora común.
 * Si `falla` no es nulo, lanza ese error en cada intento (sin guardar nada).
 */
class ImpresoraFalsa(
    private val bitacora: MutableList<String> = mutableListOf(),
    var falla: ErrorImpresora? = null,
) : ImpresoraPuerto {
    val impresiones = mutableListOf<ByteArray>()
    var intentos = 0
        private set

    /** Se completa cuando entra la primera impresión. */
    val entrada = CompletableDeferred<Unit>()

    /** Si no es nulo, cada impresión espera a que se complete (para bloquear la impresora en una prueba). */
    var compuerta: CompletableDeferred<Unit>? = null

    private val enCurso = AtomicInteger(0)

    /** Máximo de impresiones simultáneas observadas. */
    val maximoSimultaneas = AtomicInteger(0)

    override suspend fun imprimir(bytes: ByteArray) {
        intentos++
        val ahora = enCurso.incrementAndGet()
        maximoSimultaneas.updateAndGet { maxOf(it, ahora) }
        try {
            entrada.complete(Unit)
            compuerta?.await()
            falla?.let { throw it }
            impresiones += bytes
            bitacora += "imprimir"
        } finally {
            enCurso.decrementAndGet()
        }
    }

    /** Lo que devuelve el listado; si `fallaListado` no es nulo, se lanza ese error. */
    var emparejadas: List<ImpresoraEmparejada> = emptyList()
    var fallaListado: ErrorImpresora? = null

    override fun listarEmparejadas(): List<ImpresoraEmparejada> {
        fallaListado?.let { throw it }
        return emparejadas
    }
}
