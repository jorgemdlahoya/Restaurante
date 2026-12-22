package com.restaurante.impresion

import java.time.Instant

/** Resultado de procesar un trabajo; `motivo` es un texto corto, nunca contiene bytes del ticket (RNF-01). */
data class ResultadoTrabajo(
    val trabajo: TrabajoImpresion,
    val impreso: Boolean,
    val motivo: String?,
    val hora: Instant,
)
