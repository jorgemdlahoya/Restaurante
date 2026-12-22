package com.restaurante.impresion

/** Estado del papel según la respuesta de la impresora a DLE EOT 4 (RF-09). */
enum class EstadoPapel {
    ConPapel,
    SinPapel,
    Desconocido,
    ;

    companion object {
        /** DLE EOT 4: pide el estado del sensor de papel. Va en su propia escritura, nunca junto al ticket. */
        val CONSULTA: ByteArray = byteArrayOf(0x10, 0x04, 0x04)

        private const val MASCARA_FIJOS = 0x93
        private const val VALOR_FIJOS = 0x12
        private const val BITS_SIN_PAPEL = 0x60

        /** Sin respuesta, o con los bits fijos incorrectos, el estado es [Desconocido]. */
        fun desdeRespuesta(b: Byte?): EstadoPapel {
            val valor = b?.toInt() ?: return Desconocido
            return when {
                valor and MASCARA_FIJOS != VALOR_FIJOS -> Desconocido
                valor and BITS_SIN_PAPEL == BITS_SIN_PAPEL -> SinPapel
                else -> ConPapel
            }
        }
    }
}
