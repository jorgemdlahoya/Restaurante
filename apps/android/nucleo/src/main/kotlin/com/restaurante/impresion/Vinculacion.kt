package com.restaurante.impresion

/** Datos que enlazan el teléfono con una sucursal. El `codigo` es secreto: nunca se registra (Art. 1). */
data class Vinculacion(
    val servidor: String,
    val restaurante: String,
    val sucursal: String,
    val codigo: String,
) {
    override fun toString(): String =
        "Vinculacion(servidor=$servidor, restaurante=$restaurante, sucursal=$sucursal, codigo=***)"
}
