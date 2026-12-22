package com.restaurante.impresion.dobles

import com.restaurante.impresion.ConexionImpresora
import com.restaurante.impresion.ErrorImpresora
import com.restaurante.impresion.EstadoPapel
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ImpresoraPuerto
import kotlinx.coroutines.CompletableDeferred
import java.util.concurrent.atomic.AtomicInteger

/**
 * Impresora de prueba: guarda los bytes recibidos y anota en la bitácora común `abrir`, `papel`, `imprimir` y
 * `cerrar`. Si `fallaAlAbrir` no es nulo, `abrir()` lanza ese error; si `falla` no es nulo, cada envío lo lanza (sin
 * guardar nada).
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

    var fallaAlAbrir: ErrorImpresora? = null
    var papel: EstadoPapel = EstadoPapel.Desconocido

    /** Si no es nulo, cada consulta de papel lo lanza. */
    var fallaAlConsultar: ErrorImpresora? = null

    /** Se llama al entrar cada envío con su número (desde 1), para cambiar el estado a mitad de un ciclo. */
    var alEnviar: ((Int) -> Unit)? = null

    /** Llamadas a `abrir()`, hayan fallado o no. */
    var aperturas = 0
        private set
    var consultas = 0
        private set

    override suspend fun abrir(): ConexionImpresora {
        aperturas++
        bitacora += "abrir"
        fallaAlAbrir?.let { throw it }
        return object : ConexionImpresora {
            override suspend fun consultarPapel(): EstadoPapel {
                consultas++
                bitacora += "papel"
                fallaAlConsultar?.let { throw it }
                return papel
            }

            override suspend fun enviar(bytes: ByteArray) = recibir(bytes)

            override fun close() {
                bitacora += "cerrar"
            }
        }
    }

    private suspend fun recibir(bytes: ByteArray) {
        intentos++
        alEnviar?.invoke(intentos)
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
