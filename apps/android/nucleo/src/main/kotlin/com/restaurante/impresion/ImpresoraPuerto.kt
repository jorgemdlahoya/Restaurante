package com.restaurante.impresion

data class ImpresoraEmparejada(val nombre: String, val direccion: String)

/** Puerto hacia la impresora Bluetooth. Los bytes se entregan tal cual (RNF-02). */
interface ImpresoraPuerto {
    /** Abre una conexión con la impresora Activa; lanza [ErrorImpresora] si no está disponible. */
    suspend fun abrir(): ConexionImpresora

    fun listarEmparejadas(): List<ImpresoraEmparejada>

    /** Abre, envía y cierra: para un envío suelto, como el ticket de prueba. */
    suspend fun imprimir(bytes: ByteArray) {
        abrir().use { it.enviar(bytes) }
    }
}

sealed class ErrorImpresora(val motivo: String) : Exception(motivo) {
    class NoConectada : ErrorImpresora("Impresora no conectada")
    class NoEmparejada : ErrorImpresora("Impresora no emparejada")
    class PermisoDenegado : ErrorImpresora("Permiso de Bluetooth denegado")
    class BluetoothApagado : ErrorImpresora("Bluetooth apagado")
    class ErrorEnvio : ErrorImpresora("Error al enviar a la impresora")
}
