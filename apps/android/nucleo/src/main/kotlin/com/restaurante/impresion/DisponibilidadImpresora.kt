package com.restaurante.impresion

/** Lo último que se supo de la impresora al intentar usarla; [texto] es el que se muestra al usuario. */
sealed interface DisponibilidadImpresora {
    val texto: String

    data object SinComprobar : DisponibilidadImpresora {
        override val texto = "Sin comprobar"
    }

    data object Lista : DisponibilidadImpresora {
        override val texto = "Lista"
    }

    data class NoDisponible(val motivo: String) : DisponibilidadImpresora {
        override val texto = "No disponible"
    }

    data object SinPapel : DisponibilidadImpresora {
        override val texto = "Sin papel"
    }
}
