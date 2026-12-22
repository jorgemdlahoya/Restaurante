package com.restaurante.impresion

data class ImpresoraEmparejada(val nombre: String, val direccion: String)

/** Puerto hacia la impresora Bluetooth. Los bytes se entregan tal cual (RNF-02). */
interface ImpresoraPuerto {
    suspend fun imprimir(bytes: ByteArray)
    fun listarEmparejadas(): List<ImpresoraEmparejada>
}

sealed class ErrorImpresora(val motivo: String) : Exception(motivo) {
    class NoConectada : ErrorImpresora("Impresora no conectada")
    class NoEmparejada : ErrorImpresora("Impresora no emparejada")
    class PermisoDenegado : ErrorImpresora("Permiso de Bluetooth denegado")
    class ErrorEnvio : ErrorImpresora("Error al enviar a la impresora")
}
